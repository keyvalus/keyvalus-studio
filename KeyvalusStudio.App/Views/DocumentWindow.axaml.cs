using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using KeyvalusStudio.App.ViewModels;

namespace KeyvalusStudio.App.Views;

/// <summary>
/// A document floated with Window > Float. Closing the window closes the document, as closing its tab
/// would; Window > Dock puts it back as a tab and closes the window.
/// </summary>
public partial class DocumentWindow : Window
{
    private readonly MainWindowViewModel _viewModel;

    public DocumentViewModel Document { get; }

    public DocumentWindow()
    {
        InitializeComponent();
    }

    /// <param name="viewModel">The main window's view model.</param>
    /// <param name="document">The floated document.</param>
    /// <param name="templates">The main window's document templates, which pick each document's view.</param>
    public DocumentWindow(MainWindowViewModel viewModel, DocumentViewModel document, IEnumerable<IDataTemplate> templates) : this()
    {
        _viewModel = viewModel;
        Document = document;
        DataContext = viewModel;

        DataTemplates.AddRange(templates);
        Host.Content = document;
        Title = $"{document.Title} - Keyvalus Studio";

        document.PropertyChanged += OnDocumentPropertyChanged;
        Activated += (_, _) => _viewModel.OnFloatingWindowActivated(Document);
    }

    /// <summary>The user closed the window: the document closes with it.</summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        Document.PropertyChanged -= OnDocumentPropertyChanged;
        Host.Content = null;

        if (Document.IsFloating && _viewModel.Documents.Contains(Document))
        {
            _viewModel.Documents.Remove(Document);
        }

        _viewModel.OnMainWindowActivated();
    }

    private void OnDocumentPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            // Docked again: the document's tab shows it now.
            case nameof(DocumentViewModel.IsFloating) when !Document.IsFloating:
                Close();
                break;
            case nameof(DocumentViewModel.Title):
                Title = $"{Document.Title} - Keyvalus Studio";
                break;
        }
    }
}
