using RemlexonStudio.Core.Models;

namespace RemlexonStudio.App.ViewModels.Dialogs;

public sealed record StreamGroupRow(string Group, long Consumers, long Pending, string LastDeliveredId, long? Lag, StreamGroupModel Model);
