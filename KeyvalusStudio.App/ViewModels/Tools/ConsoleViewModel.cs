using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Models;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>
/// The built-in Redis console: redis-cli style prompt, commands run
/// through <see cref="RedisConsoleSession"/> on the app's own connection (SSH tunnel, TLS, saved
/// password). Up / Down walk the history, Right completes from the last command, Tab takes a suggestion (commands, subcommands, keys), Esc stops a
/// blocking command or a SUBSCRIBE. Opens as a tab next to Output, one per connection.
/// </summary>
public sealed partial class ConsoleViewModel : PanelViewModel, IConnectionDocument
{
    private const string HelpText =
        """
        Type Redis commands as in redis-cli, e.g.  SET key "a value"   GET key   HGETALL user:1
        Quotes: "..." supports \n \t \" \xHH escapes; '...' is taken literally.

          SELECT n          switch this console's database
          NODE [n]          on a cluster: list the nodes, or send keyless commands to node n
          SUBSCRIBE ch ...  listen for messages (PSUBSCRIBE for patterns); Esc stops
          Esc               stop a running blocking command (BLPOP, XREAD BLOCK, ...)
          clear / clr       clear the console
          Tab               take a suggestion; Ctrl+Space lists them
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

    /// <summary>
    /// redis-cli style prompt: "host:port>" or "host:port[2]>" outside database 0; on a cluster the node keyless
    /// commands go to (NODE changes it).
    /// </summary>
    private string BuildPrompt()
    {
        if (_session.ClusterNode is { } node)
        {
            return $"{node}> ";
        }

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
        CloseSuggestions();
        SetHint(null);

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

    #region Suggestions

    /// <summary>Most rows the list shows; it scrolls past about ten.</summary>
    private const int MaxSuggestions = 50;

    private Task<Dictionary<string, CommandDoc>> _commands;
    private CancellationTokenSource _keysCts;
    private ConsoleCompletion _completion;

    /// <summary>The user moved through the list with Up / Down, so Enter takes the selected row instead of running the line.</summary>
    private bool _navigated;

    public ObservableCollection<ConsoleSuggestion> Suggestions { get; } = [];

    [ObservableProperty] private ConsoleSuggestion _selectedSuggestion;
    [ObservableProperty] private bool _showSuggestions;

    /// <summary>The command's syntax and summary under the input, e.g. "GET key · Returns the string value of a key."</summary>
    [ObservableProperty] private string _hintSyntax = "";
    [ObservableProperty] private string _hintSummary = "";

    /// <summary>Where the word being completed starts, so the list opens under it.</summary>
    [ObservableProperty] private int _completionColumn;

    public bool HasHint => HintSyntax.Length > 0;

    partial void OnHintSyntaxChanged(string value) => OnPropertyChanged(nameof(HasHint));

    partial void OnSelectedSuggestionChanged(ConsoleSuggestion value)
    {
        // A command in the list: its hint while it is selected.
        if (value?.Doc is { } doc && value.Kind is CompletionKind.Command or CompletionKind.Subcommand)
        {
            SetHint(doc);
        }
    }

    /// <summary>
    /// The server's commands, loaded on first use. A server that refuses COMMAND (an ACL) just gets no
    /// suggestions.
    /// </summary>
    private async Task<Dictionary<string, CommandDoc>> Commands()
    {
        _commands ??= Task.Run(async () =>
        {
            try
            {
                return await RedisCommunicator.Instance.GetCommandDocs(ConnectionId);
            }
            catch (Exception)
            {
                return new Dictionary<string, CommandDoc>(StringComparer.OrdinalIgnoreCase);
            }
        });

        return await _commands;
    }

    /// <summary>
    /// The line changed: works out the word at the caret, sets the hint and fills the list (commands, a
    /// container's subcommands, or keys from the server).
    /// </summary>
    /// <param name="list">False only updates the hint (a line from the history).</param>
    /// <param name="explicitRequest">Ctrl+Space or Tab: also lists for an empty word (all commands, any keys).</param>
    public async Task UpdateSuggestions(int caret, bool list = true, bool explicitRequest = false)
    {
        var commands = await Commands();
        var line = Input ?? "";
        var completion = ConsoleCompletion.At(line, caret, commands);

        // The line changed while the commands were loading.
        if (line != Input)
        {
            return;
        }

        _completion = completion;
        CompletionColumn = completion.WordStart;

        SetHint(completion.Command ??
                (completion.Kind == CompletionKind.Command && commands.TryGetValue(completion.Word, out var typed) ? typed : null));

        _keysCts?.Cancel();

        if (!list || (completion.Word.Length == 0 && !explicitRequest && completion.Kind != CompletionKind.Subcommand))
        {
            CloseSuggestions();
            return;
        }

        switch (completion.Kind)
        {
            case CompletionKind.Command:
                Fill(commands.Values
                    .Where(c => c.Name.StartsWith(completion.Word, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.Name, StringComparer.Ordinal)
                    .Select(c => new ConsoleSuggestion(c.Name, CompletionKind.Command, c)), completion.Word);
                break;

            case CompletionKind.Subcommand:
                Fill(completion.Command.Subcommands
                    .Where(s => s.Key.StartsWith(completion.Word, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(s => new ConsoleSuggestion(s.Key.ToUpperInvariant(), CompletionKind.Subcommand, s.Value)), completion.Word);
                break;

            case CompletionKind.Key:
                await SuggestKeys(completion);
                break;

            default:
                CloseSuggestions();
                break;
        }
    }

    /// <summary>Keys starting with the word, a moment after the last keystroke so typing doesn't SCAN on every letter.</summary>
    private async Task SuggestKeys(ConsoleCompletion completion)
    {
        var cts = _keysCts = new CancellationTokenSource();

        try
        {
            await Task.Delay(150, cts.Token);

            var keys = await RedisCommunicator.Instance.SuggestKeys(ConnectionId, _session.Database, completion.Word, MaxSuggestions, cts.Token);

            if (!cts.IsCancellationRequested && ReferenceEquals(_completion, completion))
            {
                Fill(keys.Select(k => new ConsoleSuggestion(k, CompletionKind.Key)), completion.Word);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            // Suggestions are a convenience: a failed SCAN (an ACL, a timeout) just shows none.
            CloseSuggestions();
        }
    }

    private void Fill(IEnumerable<ConsoleSuggestion> items, string word)
    {
        var list = items.Take(MaxSuggestions).ToList();

        // Nothing to offer, or only what is already typed.
        if (list.Count == 0 || (list.Count == 1 && string.Equals(list[0].Text, word, StringComparison.OrdinalIgnoreCase)))
        {
            CloseSuggestions();
            return;
        }

        Suggestions.Clear();

        foreach (var item in list)
        {
            Suggestions.Add(item);
        }

        _navigated = false;
        SelectedSuggestion = Suggestions[0];
        ShowSuggestions = true;
    }

    private void SetHint(CommandDoc doc)
    {
        HintSyntax = doc is null ? "" : $"{doc.Name} {doc.Arguments}".TrimEnd();
        HintSummary = doc is null || doc.Summary.Length == 0 ? "" : doc.Summary;
    }

    public void CloseSuggestions()
    {
        _keysCts?.Cancel();
        ShowSuggestions = false;
        Suggestions.Clear();
        _navigated = false;
    }

    /// <summary>Up / Down in the open list, wrapping at the ends.</summary>
    public void MoveSuggestion(int delta)
    {
        if (Suggestions.Count == 0)
        {
            return;
        }

        var index = SelectedSuggestion is null ? -1 : Suggestions.IndexOf(SelectedSuggestion);
        SelectedSuggestion = Suggestions[((index + delta) % Suggestions.Count + Suggestions.Count) % Suggestions.Count];
        _navigated = true;
    }

    /// <summary>Enter takes the selected row only after the user picked one with the arrows.</summary>
    public bool EnterAccepts => ShowSuggestions && _navigated && SelectedSuggestion is not null;

    /// <summary>
    /// Tab (or Enter after choosing, or a click): the word at the caret becomes the suggestion, followed by a
    /// space. Keys are quoted when they need it. Returns where the caret goes.
    /// </summary>
    public int AcceptSuggestion(ConsoleSuggestion suggestion = null)
    {
        suggestion ??= SelectedSuggestion ?? Suggestions.FirstOrDefault();

        if (suggestion is null || _completion is null)
        {
            return (Input ?? "").Length;
        }

        var line = Input ?? "";
        var start = Math.Min(_completion.WordStart, line.Length);

        // The whole word is replaced, also the part after the caret.
        var end = start;

        while (end < line.Length && !char.IsWhiteSpace(line[end]))
        {
            end++;
        }

        var text = suggestion.IsKey ? ConsoleCompletion.Quote(suggestion.Text) : suggestion.Text;
        var rest = line[end..].TrimStart();

        Input = line[..start] + text + " " + rest;
        CloseSuggestions();

        return start + text.Length + 1;
    }

    #endregion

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
