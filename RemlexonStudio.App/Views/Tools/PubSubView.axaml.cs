using Avalonia.Controls;
using Avalonia.Input;
using RemlexonStudio.App.ViewModels.Tools;
using RemlexonStudio.Core.Models;

namespace RemlexonStudio.App.Views.Tools;

public partial class PubSubView : UserControl
{
    private PubSubViewModel _viewModel;

    public PubSubView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.MessagesAdded -= OnMessagesAdded;
        }

        _viewModel = DataContext as PubSubViewModel;

        if (_viewModel is not null)
        {
            _viewModel.MessagesAdded += OnMessagesAdded;
        }
    }

    /// <summary>Follow the newest message unless the user has moved to an older one.</summary>
    private void OnMessagesAdded()
    {
        if (_viewModel is not { Messages.Count: > 0 } vm)
        {
            return;
        }

        var selected = vm.SelectedMessage;

        if (selected is null || ReferenceEquals(selected, vm.Messages[^1]) || vm.Messages.Count < 2 || ReferenceEquals(selected, vm.Messages[^2]))
        {
            MessagesGrid.ScrollIntoView(vm.Messages[^1], null);
        }
    }

    private void OnChannelKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _viewModel?.SubscribeCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnSubscriptionsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            _viewModel?.UnsubscribeCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnChannelsDoubleTapped(object sender, TappedEventArgs e)
    {
        if (ChannelsGrid.SelectedItem is PubSubChannelModel channel)
        {
            _viewModel?.SubscribeToChannelCommand.Execute(channel);
        }
    }

    private void OnPublishKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _viewModel?.PublishCommand.Execute(null);
            e.Handled = true;
        }
    }
}
