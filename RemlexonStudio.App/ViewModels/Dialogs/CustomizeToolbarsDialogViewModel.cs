using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.App.Utils;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// Customize... from a tool bar's menu or View > Toolbars: which tool bars show, and which buttons the
/// selected one has. Changes apply at once, as in Visual Studio, so the dialog only has Close.
/// </summary>
public sealed partial class CustomizeToolbarsDialogViewModel : DialogViewModel
{
    [ObservableProperty] private ToolbarItem _selectedToolbar;

    public IReadOnlyList<ToolbarItem> Toolbars { get; }

    public CustomizeToolbarsDialogViewModel(IReadOnlyList<ToolbarDefinition> toolbars)
    {
        Title = "Customize";
        ShowOk = false;
        CancelText = "Close";
        CancelResult = true;

        Toolbars = [.. toolbars.Select(t => new ToolbarItem(t))];
        _selectedToolbar = Toolbars.FirstOrDefault();
    }

    /// <summary>Every button of the selected tool bar shows again.</summary>
    [RelayCommand]
    private void ResetToolbar()
    {
        if (SelectedToolbar is { } toolbar)
        {
            ToolbarLayout.ResetToolbar(toolbar.Title);
            toolbar.Refresh();
        }
    }
}

/// <summary>A tool bar in the Customize dialog; its check box shows or hides it.</summary>
public sealed partial class ToolbarItem : ObservableObject
{
    public string Title { get; }

    public IReadOnlyList<ToolbarButtonItem> Buttons { get; }

    public bool IsVisible
    {
        get => ToolbarLayout.IsToolbarVisible(Title);
        set => SetVisible(value);
    }

    public ToolbarItem(ToolbarDefinition definition)
    {
        Title = definition.Title;
        Buttons = [.. definition.Buttons.Select(b => new ToolbarButtonItem(Title, b))];
    }

    public void Refresh()
    {
        foreach (var button in Buttons)
        {
            button.Refresh();
        }
    }

    private void SetVisible(bool value)
    {
        ToolbarLayout.SetToolbarVisible(Title, value);
        OnPropertyChanged(nameof(IsVisible));
    }
}

/// <summary>A button of a tool bar in the Customize dialog; its check box adds or removes it.</summary>
public sealed partial class ToolbarButtonItem(string toolbar, ToolbarButtonDefinition definition) : ObservableObject
{
    public string Name => definition.Name;

    public string Icon => definition.Icon;

    public string Gesture => definition.Gesture;

    public bool IsVisible
    {
        get => ToolbarLayout.IsButtonVisible(toolbar, Name);
        set => SetVisible(value);
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsVisible));
    }

    private void SetVisible(bool value)
    {
        ToolbarLayout.SetButtonVisible(toolbar, Name, value);
        OnPropertyChanged(nameof(IsVisible));
    }
}
