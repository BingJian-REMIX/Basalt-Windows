using System.IO;
using System.Text;

namespace Basalt.Common;

/// <summary>
/// 进程级日志：按天写入 %LOCALAPPDATA%\Basalt\logs\basalt-yyyyMMdd.log。
/// 日志失败必须静默，绝不能把诊断功能变成新的崩溃源。
/// </summary>
public static class AppLog
{
    private static readonly object Gate = new();

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Basalt", "logs", $"basalt-{DateTime.Now:yyyyMMdd}.log");

    public static void Info(string message) => Write("INFO", message, null);
    public static void Warn(string message) => Write("WARN", message, null);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);
    public static void Fatal(string message, Exception? ex = null) => Write("FATAL", message, ex);

    public static void Write(string level, string message, Exception? ex = null)
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append('[').Append(DateTime.Now.ToString("O")).Append("] ")
              .Append(level).Append(" pid=").Append(Environment.ProcessId)
              .Append(" tid=").Append(Environment.CurrentManagedThreadId)
              .Append(' ').Append(message);
            if (ex != null) sb.AppendLine().Append(ex);
            sb.AppendLine();

            lock (Gate)
            {
                string dir = Path.GetDirectoryName(FilePath)!;
                Directory.CreateDirectory(dir);
                using var fs = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var writer = new StreamWriter(fs, new UTF8Encoding(false));
                writer.Write(sb.ToString());
            }
        }
        catch
        {
            // 日志本身不抛异常
        }
    }
}
