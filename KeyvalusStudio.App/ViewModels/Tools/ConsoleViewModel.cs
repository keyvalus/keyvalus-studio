using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>
/// The built-in Redis console: redis-cli style prompt, commands run
/// through <see cref="RedisConsoleSession"/> on the app's own connection (SSH tunnel, TLS, saved
/// password). Up / Down walk the history, Right completes from the last command, Esc stops a
/// blocking command or a SUBSCRIBE. Opens as a tab next to Output, one per connection.
/// </summary>
public sealed partial class ConsoleViewModel : PanelViewModel, IConnectionDocument
{
    private const string HelpText =
        """
        Type Redis commands as in redis-cli, e.g.  SET key "a value"   GET key   HGETALL user:1
        Quotes: "..." supports \n \t \" \xHH escapes; '...' is taken literally.

          SELECT n          switch this console's database
          SUBSCRIBE ch ...  listen for messages (PSUBSCRIBE for patterns); Esc stops
          Esc               stop a running blocking command (BLPOP, XREAD BLOCK, ...)
          clear / clr       clear the console
          help              show this text

        Not available here: MONITOR, MULTI/EXEC/WATCH, AUTH, HELLO, QUIT.
        """;

    private readonly ConnectionModel _connection;
    private readonly RedisConsoleSession _session;
    private readonly CancellationTokenSource _closing = new();
    private readonly List<string> _history = [];

    private CancellationTokenSource _commandCts;
    private int _historyPosition;

    [ObservableProperty] private string _prompt = "";
    [ObservableProperty] private string _input = "";

    /// <summary>A command is running: its reply prints the next prompt.</summary>
    [ObservableProperty] private bool _isBusy;

    public string ConnectionId { get; }

    public override string CategoryConnectionId => ConnectionId;

    public override string Title => $"Console - {_connection.Name}";

    public override string Icon => Icons.Get("CMD");

    /// <summary>A line to append; the view keeps the text (with its color) itself.</summary>
    public event Action<string, ConsoleLineKind> LineWritten;

    /// <summary>Clear All / "clear": the view empties its text.</summary>
    public event Action Cleared;

    public ConsoleViewModel(ConnectionModel connection)
    {
        _connection = connection;
        ConnectionId = connection.Id;

        // Start in the connection's configured database when it names one.
        _session = new RedisConsoleSession(connection.Id, connection.Database >= 0 ? connection.Database : 0);
        _session.MessageReceived += OnMessageReceived;

        Prompt = BuildPrompt();
    }

    /// <summary>redis-cli style prompt: "host:port>" or "host:port[2]>" outside database 0.</summary>
    private string BuildPrompt()
    {
        var database = _session.Database == 0 ? "" : $"[{_session.Database}]";

        return $"{_connection.ConnectionString}{database}> ";
    }

    private void Write(string text, ConsoleLineKind kind)
    {
        LineWritten?.Invoke(text, kind);
    }

    /// <summary>Enter: echoes the prompt and command, runs it, prints the reply.</summary>
    [RelayCommand]
    private async Task Submit()
    {
        var command = Input.Trim();
        Input = "";

        Write(Prompt + command, ConsoleLineKind.Command);

        if (command.Length == 0)
        {
            return;
        }

        AddToHistory(command);

        if (command is "clr" or "clear")
        {
            Clear();
            return;
        }

        if (command.Equals("help", StringComparison.OrdinalIgnoreCase))
        {
            Write(HelpText, ConsoleLineKind.Output);
            return;
        }

        if (_session.IsListening)
        {
            Write("Listening for messages; press Esc to stop first.", ConsoleLineKind.Error);
            return;
        }

        if (IsBusy)
        {
            Write("The previous command is still running; press Esc to stop it.", ConsoleLineKind.Error);
            return;
        }

        IsBusy = true;
        _commandCts = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);

        try
        {
            var reply = await _session.ExecuteAsync(command, _commandCts.Token);

            if (reply.Text.Length > 0)
            {
                Write(reply.Text, reply.IsError ? ConsoleLineKind.Error : ConsoleLineKind.Output);
            }

            // SELECT changes the prompt from now on.
            Prompt = BuildPrompt();
        }
        catch (OperationCanceledException)
        {
            if (!_closing.IsCancellationRequested)
            {
                Write("(interrupted)", ConsoleLineKind.Error);
            }
        }
        catch (Exception ex)
        {
            Write($"(error) {ex.Message}", ConsoleLineKind.Error);
        }
        finally
        {
            IsBusy = false;
            _commandCts?.Dispose();
            _commandCts = null;
        }
    }

    /// <summary>Esc: stops a running command, or ends a SUBSCRIBE.</summary>
    [RelayCommand]
    private async Task Interrupt()
    {
        if (IsBusy)
        {
            _commandCts?.Cancel();
            return;
        }

        if (!_session.IsListening)
        {
            return;
        }

        try
        {
            await _session.StopListeningAsync();
            Write("(unsubscribed)", ConsoleLineKind.Output);
        }
        catch (Exception ex)
        {
            Write($"(error) {ex.Message}", ConsoleLineKind.Error);
        }
    }

    [RelayCommand]
    private void Clear()
    {
        Cleared?.Invoke();
    }

    /// <summary>Pub/sub messages arrive on a library thread.</summary>
    private void OnMessageReceived(string text)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_closing.IsCancellationRequested)
            {
                Write(text, ConsoleLineKind.Output);
            }
        });
    }

    #region History (CommandHistory)

    /// <summary>Up: the previous command, if there is one.</summary>
    public void HistoryPrevious()
    {
        if (_historyPosition > 0)
        {
            Input = _history[--_historyPosition];
        }
    }

    /// <summary>Down: the next command, if there is one.</summary>
    public void HistoryNext()
    {
        if (_historyPosition < _history.Count - 1)
        {
            Input = _history[++_historyPosition];
        }
    }

    /// <summary>Right at the end of the line: one more character of the last command, when the input is its start.</summary>
    public bool CompleteFromLast()
    {
        var last = _history.Count == 0 ? null : _history[^1];

        if (last is null || last.Length <= Input.Length || !last.StartsWith(Input, StringComparison.Ordinal))
        {
            return false;
        }

        Input = last[..(Input.Length + 1)];
        return true;
    }

    /// <summary>Running the same command twice in a row is recorded once; navigation goes back to the end.</summary>
    private void AddToHistory(string command)
    {
        if (_history.Count == 0 || _history[^1] != command)
        {
            _history.Add(command);
        }

        _historyPosition = _history.Count;
    }

    #endregion

    /// <summary>Ends a running blocking command and the console's subscriptions.</summary>
    public override void OnClosed()
    {
        _closing.Cancel();
        _session.MessageReceived -= OnMessageReceived;
        _session.Dispose();
    }
}
