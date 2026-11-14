using System.Globalization;
using System.Text;

namespace PlitkaWidgets.Core;

/// <summary>
/// Минимальный лог: только ошибки и строка с временем старта.
/// Файл ограничен по размеру и не растёт бесконечно, как старый startup.log.
/// </summary>
public static class Log
{
    private const long MaxBytes = 256 * 1024;
    private static readonly Lock Gate = new();

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null)
        => Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        try
        {
            var line = string.Create(CultureInfo.InvariantCulture,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
            lock (Gate)
            {
                var path = AppPaths.LogFile;
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Move(path, path + ".old", overwrite: true);
                }

                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch (IOException)
        {
            // Лог не должен валить приложение.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
