using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>One page of Server Info: an INFO section as name / value rows.</summary>
public sealed record InfoPage(string Header, IReadOnlyList<InfoItem> Items);
