using CommunityToolkit.Mvvm.ComponentModel;
using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A subscription row; its message count is read again on every refresh tick.</summary>
public sealed partial class SubscriptionRow(PubSubSubscription subscription) : ObservableObject
{
    public PubSubSubscription Subscription { get; } = subscription;

    public string Name => Subscription.Name;

    public string Kind => Subscription.Kind;

    public long Received => Subscription.Received;

    public void Refresh()
    {
        OnPropertyChanged(nameof(Received));
    }
}
