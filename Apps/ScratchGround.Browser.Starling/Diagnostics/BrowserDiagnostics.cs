using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ScratchGround.Browser.Starling.Diagnostics;

/// <summary>
/// Centralized console and debugger diagnostic logging for <c>ScratchGround.Browser.Starling</c>
/// and the underlying <c>Starling.Engine</c> (<see cref="ILoggerFactory"/>).
/// </summary>
public static class BrowserDiagnostics
{
    private static readonly Lock WriteLock = new();
    private static TextWriter? customWriter;
    private static volatile bool verbose;

    public static bool Verbose
    {
        get => verbose;
        set => verbose = value;
    }

    public static ILoggerFactory LoggerFactory { get; } = new ConsoleLoggerFactory();

    public static void Configure(bool enableVerbose, TextWriter? writer = null)
    {
        lock (WriteLock)
        {
            verbose = enableVerbose;
            customWriter = writer;
        }
    }

    public static void LogInfo(string category, string message)
        => Write(LogLevel.Information, category, message, exception: null);

    public static void LogWarning(string category, string message, Exception? exception = null)
        => Write(LogLevel.Warning, category, message, exception);

    public static void LogError(string category, string message, Exception? exception = null)
        => Write(LogLevel.Error, category, message, exception);

    public static void LogSlow(string category, string operation, long elapsedMs, string? detail = null)
    {
        string suffix = string.IsNullOrWhiteSpace(detail) ? string.Empty : $" ({detail})";
        Write(LogLevel.Warning, category, $"SLOW {operation}: {elapsedMs} ms{suffix}", exception: null);
    }

    internal static bool IsEnabledForCategory(string category, LogLevel level)
    {
        if (level == LogLevel.None)
        {
            return false;
        }

        if (verbose)
        {
            return level >= LogLevel.Debug;
        }

        bool isBrowserCategory = category.StartsWith("Browser", StringComparison.Ordinal);
        return isBrowserCategory ? level >= LogLevel.Information : level >= LogLevel.Warning;
    }

    internal static void Write(LogLevel level, string category, string message, Exception? exception)
    {
        if (!IsEnabledForCategory(category, level))
        {
            return;
        }

        string formatted = FormatLine(DateTime.Now, level, category, message, exception);
        lock (WriteLock)
        {
            TextWriter target = customWriter ?? Console.Error;
            try
            {
                target.WriteLine(formatted);
                target.Flush();
            }
            catch
            {
                // Never let logging failures crash the browser process.
            }

            if (customWriter is null && Debugger.IsAttached)
            {
                Debug.WriteLine(formatted);
            }
        }
    }

    internal static string FormatLine(
        DateTime timestamp,
        LogLevel level,
        string category,
        string message,
        Exception? exception)
    {
        string shortLevel = level switch
        {
            LogLevel.Trace => "TRCE",
            LogLevel.Debug => "DBUG",
            LogLevel.Information => "INFO",
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERR ",
            LogLevel.Critical => "CRIT",
            _ => "LOG "
        };

        var sb = new StringBuilder(160);
        sb.Append('[');
        sb.Append(timestamp.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture));
        sb.Append("] [");
        sb.Append(shortLevel);
        sb.Append("] [");
        sb.Append(ShortenCategory(category));
        sb.Append("] ");
        sb.Append(message);

        if (exception is not null)
        {
            sb.AppendLine();
            sb.Append(exception);
        }

        return sb.ToString();
    }

    private static string ShortenCategory(string category)
    {
        if (string.IsNullOrEmpty(category))
        {
            return "Browser";
        }

        if (category.StartsWith("Starling.", StringComparison.Ordinal))
        {
            int lastDot = category.LastIndexOf('.');
            if (lastDot > 0 && lastDot < category.Length - 1)
            {
                return "Starling." + category[(lastDot + 1)..];
            }
        }

        return category;
    }

    private sealed class ConsoleLoggerFactory : ILoggerFactory
    {
        public void AddProvider(ILoggerProvider provider)
        {
        }

        public ILogger CreateLogger(string categoryName) => new ConsoleLogger(categoryName);

        public void Dispose()
        {
        }
    }

    private sealed class ConsoleLogger(string categoryName) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => IsEnabledForCategory(categoryName, logLevel);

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

            string message = formatter(state, exception);
            if (string.IsNullOrEmpty(message) && exception is null)
            {
                return;
            }

            Write(logLevel, categoryName, message, exception);
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }
}
