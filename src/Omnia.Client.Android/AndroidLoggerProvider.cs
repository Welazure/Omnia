using System;
using Microsoft.Extensions.Logging;

namespace Omnia.Client.Android;

/// <summary>Routes client logs to logcat so field failures are visible without a debugger.</summary>
public sealed class AndroidLoggerProvider : ILoggerProvider
{
    private const string Tag = "Omnia";

    public ILogger CreateLogger(string categoryName) => new AndroidLogger(categoryName);

    public void Dispose()
    {
    }

    private sealed class AndroidLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = $"{category}: {formatter(state, exception)}";
            if (exception is not null)
            {
                message += Environment.NewLine + exception;
            }

            switch (logLevel)
            {
                case LogLevel.Error or LogLevel.Critical:
                    global::Android.Util.Log.Error(Tag, message);
                    break;
                case LogLevel.Warning:
                    global::Android.Util.Log.Warn(Tag, message);
                    break;
                default:
                    global::Android.Util.Log.Info(Tag, message);
                    break;
            }
        }
    }
}
