namespace RemlexonStudio.App.ViewModels;

/// <summary>A tab or panel that belongs to one connection; it closes when the connection does.</summary>
public interface IConnectionDocument
{
    string ConnectionId { get; }
}
