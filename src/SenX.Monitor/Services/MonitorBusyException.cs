namespace SenX.Monitor.Services;

/// <summary>Too many long reads of history are going, so this one was turned down. The page tries again by itself.</summary>
public sealed class MonitorBusyException() : Exception("Monitor is reading a lot of history for others just now.");
