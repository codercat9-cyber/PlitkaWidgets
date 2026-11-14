namespace PlitkaWidgets.Core;

/// <summary>
/// Где лежат данные. Приложение портабельное: профили хранятся рядом с exe в Profiles\.
/// Если папка exe недоступна для записи (например, Program Files) — данные уходят в %LOCALAPPDATA%\PlitkaWidgets.
/// Кэш иконок всегда в %LOCALAPPDATA%: его можно удалить в любой момент, он пересоздаётся.
/// </summary>
public static class AppPaths
{
    public const string AppFolderName = "PlitkaWidgets";

    private static readonly Lazy<string> DataRootLazy = new(ResolveDataRoot);

    /// <summary>Каталог с exe.</summary>
    public static string BaseDir { get; } = AppContext.BaseDirectory;

    /// <summary>Полный путь к текущему exe.</summary>
    public static string ExePath { get; } = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "PlitkaWidgets.exe");

    /// <summary>Корень данных (содержит Profiles\ и лог).</summary>
    public static string DataRoot => DataRootLazy.Value;

    public static string ProfilesDir => Path.Combine(DataRoot, "Profiles");

    public static string LogFile => Path.Combine(DataRoot, "plitka.log");

    public static string LocalCacheDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName);

    public static string IconCacheDir => Path.Combine(LocalCacheDir, "IconCache");

    private static string ResolveDataRoot()
    {
        if (IsWritable(BaseDir)) return BaseDir;
        Directory.CreateDirectory(LocalCacheDir);
        return LocalCacheDir;
    }

    private static bool IsWritable(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".plitka-write-test");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }
}
