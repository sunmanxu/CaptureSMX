using System;
using System.IO;
using System.Text;

namespace CaptureSMX.Services
{
    public sealed class Logger
    {
        readonly object _lock = new();
        public string LogDirectory { get; }
        public string CurrentLogPath => Path.Combine(LogDirectory, $"capture-{DateTime.Now:yyyyMMdd}.log");

        public Logger(string logDirectory)
        {
            LogDirectory = logDirectory;
            try { Directory.CreateDirectory(LogDirectory); } catch { }
        }

        public void Info(string message) => Write("INFO", message);
        public void Warn(string message) => Write("WARN", message);
        public void Error(string message) => Write("ERROR", message);
        public void Error(string message, Exception ex) => Write("ERROR", $"{message} | {ex.GetType().Name}: {ex.Message} | HRESULT=0x{ex.HResult:X8} | {ex.StackTrace?.Replace("\r\n", " <- ").Replace("\n", " <- ")}");

        void Write(string level, string message)
        {
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
            lock (_lock)
            {
                try
                {
                    Directory.CreateDirectory(LogDirectory);
                    File.AppendAllText(CurrentLogPath, line + Environment.NewLine, new UTF8Encoding(false));
                }
                catch { }
            }
            try { System.Diagnostics.Debug.WriteLine(line); } catch { }
        }
    }
}
