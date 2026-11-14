using Microsoft.Win32;

namespace PlitkaWidgets.Core;

/// <summary>
/// Автозапуск через стандартный ключ HKCU\...\Run — так делают обычные программы,
/// без скриптов, планировщика и прав администратора. Включается только по желанию пользователя.
/// </summary>
public static class AutoStart
{
    public const string ValueName = "PlitkaWidgets";
    public const string Argument = "--autostart";

    /// <summary>Имя записи версии 1.x (wscript.exe delayed_start.vbs).</summary>
    public const string LegacyValueName = "NativeFolderWidget";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static string CommandFor(string exePath) => $"\"{exePath}\" {Argument}";

    /// <summary>Включён ли автозапуск именно этого exe (и не отключён ли он в диспетчере задач).</summary>
    public static bool IsEnabled(string exePath)
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        if (run?.GetValue(ValueName) is not string cmd) return false;
        if (!PointsTo(cmd, exePath)) return false;
        return !IsDisabledInTaskManager(ValueName);
    }

    public static void Enable(string exePath)
    {
        using (var run = Registry.CurrentUser.CreateSubKey(RunKey, writable: true))
        {
            run.SetValue(ValueName, CommandFor(exePath), RegistryValueKind.String);
        }

        // Если пользователь раньше отключал запись в диспетчере задач, явное включение снимает этот флаг.
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    public static void Disable()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        run?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// Переезд с версии 1.x: если в Run висит «wscript.exe …\delayed_start.vbs» из нашей папки,
    /// заменяем его прямым запуском exe (без VBS и 15-секундной паузы). Выбор пользователя сохраняется:
    /// был автозапуск — остаётся, был отключён в диспетчере задач — не включаем.
    /// </summary>
    public static bool MigrateLegacy(string exePath, string baseDir)
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (run?.GetValue(LegacyValueName) is not string legacy) return false;

        var vbs = Path.Combine(baseDir, "delayed_start.vbs");
        if (!legacy.Contains(vbs, StringComparison.OrdinalIgnoreCase)) return false;

        var wasDisabled = IsDisabledInTaskManager(LegacyValueName);
        run.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        using (var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true))
        {
            approved?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        }

        if (!wasDisabled)
        {
            Enable(exePath);
        }

        Log.Info($"Автозапуск 1.x (VBS) заменён на прямой запуск exe, включён: {!wasDisabled}");
        return true;
    }

    internal static bool PointsTo(string command, string exePath)
    {
        var cmd = command.Trim();
        string path;
        if (cmd.StartsWith('"'))
        {
            var end = cmd.IndexOf('"', 1);
            path = end > 1 ? cmd[1..end] : cmd.Trim('"');
        }
        else
        {
            var space = cmd.IndexOf(' ', StringComparison.Ordinal);
            path = space > 0 ? cmd[..space] : cmd;
        }

        return string.Equals(Path.GetFullPath(path), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Диспетчер задач хранит «Отключено» как первый байт 0x03 (0x02/0x06 — включено).</summary>
    private static bool IsDisabledInTaskManager(string valueName)
    {
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        return approved?.GetValue(valueName) is byte[] { Length: > 0 } data && (data[0] & 0x01) != 0;
    }
}
