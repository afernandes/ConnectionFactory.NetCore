using Microsoft.Extensions.Logging;

namespace ConnectionFactory.Tests;

internal sealed class RecordingSessionLogger : ILogger<CfConnection>
{
    public List<string> Messages { get; } = [];
    public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Debug;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
}
