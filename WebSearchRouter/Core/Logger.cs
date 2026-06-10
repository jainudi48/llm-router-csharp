using System.Collections.Concurrent;

namespace WebSearchRouter.Core;

public static class Logger
{
    private static readonly object _fileLock = new();
    private static readonly ConcurrentQueue<string> _buffer = new();
    private static string _logPath = "log.txt";
    private static bool _consoleEcho = true;
    private static volatile bool _initialized;

    public static void Initialize(string path = "log.txt", bool consoleEcho = false)
    {
        _logPath = path;
        _consoleEcho = consoleEcho;
        if (File.Exists(_logPath))
        {
            File.Delete(_logPath);
        }
        using (File.Create(_logPath)) { }
        _initialized = true;
        Log("INIT", "Logger initialized; log.txt cleared.");
    }

    public static void Log(string category, string message)
    {
        if (!_initialized) return;
        var ts = DateTime.UtcNow.ToString("HH:mm:ss.fff");
        var tid = Environment.CurrentManagedThreadId;
        var line = $"[{ts}][T{tid:D3}][{category}] {message}";
        _buffer.Enqueue(line);
        if (_consoleEcho) Console.WriteLine(line);
        TryFlush();
    }

    private static void TryFlush()
    {
        if (!Monitor.TryEnter(_fileLock)) return;
        try
        {
            var sb = new System.Text.StringBuilder();
            while (_buffer.TryDequeue(out var line))
            {
                sb.AppendLine(line);
            }
            if (sb.Length > 0)
            {
                File.AppendAllText(_logPath, sb.ToString());
            }
        }
        finally
        {
            Monitor.Exit(_fileLock);
        }
    }

    public static void Flush()
    {
        lock (_fileLock)
        {
            var sb = new System.Text.StringBuilder();
            while (_buffer.TryDequeue(out var line))
            {
                sb.AppendLine(line);
            }
            if (sb.Length > 0)
            {
                File.AppendAllText(_logPath, sb.ToString());
            }
        }
    }
}
