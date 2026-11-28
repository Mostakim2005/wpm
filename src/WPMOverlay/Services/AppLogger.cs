using System;
using System.IO;
using System.Text;

namespace WPMOverlay.Services
{
    /// <summary>
    /// Thread-safe bounded diagnostic logger (%APPDATA%\WPMOverlay\error.log).
    /// Never logs keystroke identities or user-typed text.
    /// </summary>
    public static class AppLogger
    {
        private const long MaxLogBytes = 512 * 1024;
        private static readonly UTF8Encoding Utf8NoBom = new(false);
        private static readonly object LogLock = new();

        private static string DefaultLogPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WPMOverlay",
            "error.log");

        public static void LogError(string source, Exception ex, string? logPath = null)
        {
            WriteEntry("ERROR", source, $"{ex.GetType().FullName}: {ex.Message}{Environment.NewLine}{ex.StackTrace}", logPath);
        }

        public static void LogWarning(string source, string message, string? logPath = null)
        {
            WriteEntry("WARN", source, message, logPath);
        }

        private static void WriteEntry(string level, string source, string details, string? logPath)
        {
            try
            {
                string targetPath = string.IsNullOrWhiteSpace(logPath) ? DefaultLogPath : logPath;
                string? folder = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                lock (LogLock)
                {
                    if (File.Exists(targetPath) && new FileInfo(targetPath).Length > MaxLogBytes)
                    {
                        File.Move(targetPath, targetPath + ".old", overwrite: true);
                    }

                    string entry = $"[{DateTime.UtcNow:O}] [{level}] [{source}] {details}{Environment.NewLine}{Environment.NewLine}";
                    File.AppendAllText(targetPath, entry, Utf8NoBom);
                }
            }
            catch
            {
            }
        }
    }
}
