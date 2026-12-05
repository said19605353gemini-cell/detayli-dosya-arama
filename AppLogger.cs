using System;
using System.IO;

namespace WizFileUltra
{
    public static class AppLogger
    {
        private static readonly string LogDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WizFileUltra");

        private static readonly string LogFile = Path.Combine(LogDir, "error_log.txt");
        private static readonly object _lock = new object();

        public static void Clear()
        {
            try
            {
                lock (_lock)
                {
                    if (File.Exists(LogFile)) File.Delete(LogFile);
                }
            }
            catch { }
        }

        public static void Error(string message, Exception ex)
        {
            try
            {
                lock (_lock)
                {
                    if (!Directory.Exists(LogDir)) Directory.CreateDirectory(LogDir);
                    string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ERROR] {message} - {ex?.Message}{Environment.NewLine}{ex?.StackTrace}{Environment.NewLine}";
                    File.AppendAllText(LogFile, line);
                }
            }
            catch { }
        }
    }
}
