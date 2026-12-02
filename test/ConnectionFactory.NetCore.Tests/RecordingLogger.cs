using Microsoft.Extensions.Logging;

namespace ConnectionFactoryTests;

internal sealed class RecordingLogger : ILogger
{
    internal List<string> Messages { get; } = new();

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
        Exception exception, Func<TState, Exception, string> formatter)
    {
        Messages.Add(formatter(state, exception));
    }
}
