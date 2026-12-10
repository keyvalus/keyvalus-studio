namespace KeyvalusStudio.Core.Models;

/// <summary>A node of a Redis Cluster: its address (host:port) and whether it is a replica.</summary>
public sealed record ClusterNodeModel(string Name, bool IsReplica);
