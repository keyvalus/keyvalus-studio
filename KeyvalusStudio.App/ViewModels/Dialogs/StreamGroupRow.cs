using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

public sealed record StreamGroupRow(string Group, long Consumers, long Pending, string LastDeliveredId, long? Lag, StreamGroupModel Model);
