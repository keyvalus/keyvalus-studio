using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>
/// Pub/Sub's received messages. New ones are added one by one (cheap appends the grid follows);
/// the oldest are dropped in one go with a single Reset, rather than a RemoveAt(0) per message,
/// each of which shifted the whole list and redrew the grid.
/// </summary>
public sealed class MessageList : ObservableCollection<PubSubMessage>
{
    public void RemoveOldest(int count)
    {
        count = Math.Min(count, Count);

        if (count <= 0)
        {
            return;
        }

        CheckReentrancy();

        if (Items is List<PubSubMessage> list)
        {
            list.RemoveRange(0, count);
        }
        else
        {
            for (var i = 0; i < count; i++)
            {
                Items.RemoveAt(0);
            }
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
