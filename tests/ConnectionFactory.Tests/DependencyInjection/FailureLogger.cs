using Microsoft.Extensions.Logging;

namespace ConnectionFactory.Tests;

internal sealed class FailureLogger : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (formatter(state, exception).Contains("ended with", StringComparison.Ordinal))
            throw new InvalidOperationException("Failure in diagnostic provider");
    }
}
