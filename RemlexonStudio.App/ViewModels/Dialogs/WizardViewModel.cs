using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// The Export / Import Keys wizards' shell: a list of steps on the
/// left, a heading, the step's page, and Back / Next / Execute / Cancel. Execute adds a run step,
/// then a Finish step, and turns into Finish, which closes the wizard. The steps cannot be changed
/// while it runs or once it has finished.
/// </summary>
public abstract partial class WizardViewModel : DialogViewModel
{
    private readonly int _setupSteps;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPage0), nameof(IsPage1), nameof(IsPage2), nameof(IsPage3), nameof(IsPage4))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(NextCommand))]
    private int _stepIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeStep))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(NextCommand), nameof(ExecuteCommand), nameof(CancelWizardCommand))]
    private bool _isRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeStep))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(NextCommand), nameof(CancelWizardCommand))]
    private bool _isFinished;

    [ObservableProperty] private string _executeText;

    /// <summary>When Execute may start (the import also needs keys to import).</summary>
    protected virtual bool CanStart => true;

    protected abstract string RunStepName { get; }

    /// <summary>What Finish returns (the import: whether anything was written).</summary>
    protected virtual bool FinishResult => true;

    public ObservableCollection<string> Steps { get; } = [];

    public abstract string Heading { get; }

    public abstract string Subheading { get; }

    /// <summary>The 64 px picture at the right of the header.</summary>
    public abstract string Icon { get; }

    public bool CanChangeStep => !IsRunning && !IsFinished;

    public bool IsPage0 => StepIndex == 0;

    public bool IsPage1 => StepIndex == 1;

    public bool IsPage2 => StepIndex == 2;

    public bool IsPage3 => StepIndex == 3;

    public bool IsPage4 => StepIndex == 4;

    protected WizardViewModel(string executeText, params string[] setupSteps)
    {
        _executeText = executeText;
        _setupSteps = setupSteps.Length;

        foreach (var step in setupSteps)
        {
            Steps.Add(step);
        }
    }

    protected void RefreshCanStart()
    {
        ExecuteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Escape or the close button while it runs: the wizard stays open until the run ends.</summary>
    protected override Task<bool> ConfirmCancelWhileBusyAsync()
    {
        return Task.FromResult(false);
    }

    /// <summary>A reason not to start, or null.</summary>
    protected virtual string Validate()
    {
        return null;
    }

    /// <summary>Does the work; must not throw (it ends on the Finish page either way).</summary>
    protected abstract Task RunAsync();

    private bool CanBack()
    {
        return CanChangeStep && StepIndex > 0;
    }

    private bool CanNext()
    {
        return CanChangeStep && StepIndex < _setupSteps - 1;
    }

    [RelayCommand(CanExecute = nameof(CanBack))]
    private void Back()
    {
        StepIndex--;
    }

    [RelayCommand(CanExecute = nameof(CanNext))]
    private void Next()
    {
        StepIndex++;
    }

    private bool CanExecuteWizard()
    {
        return !IsRunning && (IsFinished || CanStart);
    }

    /// <summary>Export / Import: checks, runs on its own step, then shows Finish. Finish closes.</summary>
    [RelayCommand(CanExecute = nameof(CanExecuteWizard))]
    private async Task Execute()
    {
        if (IsFinished)
        {
            Close(FinishResult);
            return;
        }

        Error = null;

        if (Validate() is { } error)
        {
            Error = error;
            return;
        }

        IsRunning = true;
        IsBusy = true;
        Steps.Add(RunStepName);
        StepIndex = Steps.Count - 1;

        try
        {
            await RunAsync();
        }
        finally
        {
            IsRunning = false;
            IsBusy = false;
            IsFinished = true;
            Steps.Add("Finish");
            StepIndex = Steps.Count - 1;
            ExecuteText = "Finish";
            ExecuteCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanCancelWizard()
    {
        return !IsRunning && !IsFinished;
    }

    [RelayCommand(CanExecute = nameof(CanCancelWizard))]
    private void CancelWizard()
    {
        Close(false);
    }
}
