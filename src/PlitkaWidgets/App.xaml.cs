using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using PlitkaWidgets.Core;
using PlitkaWidgets.Interop;
using PlitkaWidgets.Services;
using PlitkaWidgets.Tiles;
using PlitkaWidgets.Windows;

namespace PlitkaWidgets;

/// <summary>
/// Один процесс — все плитки + менеджер. Аргументы:
///   (без аргументов) — поднять плитки; если уже запущено — открыть менеджер в работающей копии;
///   --manager        — поднять плитки и сразу открыть менеджер;
///   --autostart      — тихий старт вместе с Windows (менеджер не показывается).
/// </summary>
public partial class App : Application
{
    private SingleInstance? _instance;
    private ProfileWatcher? _watcher;
    private ManagerWindow? _manager;
    private DispatcherTimer? _wallpaperDebounce;
    private DispatcherTimer? _layoutDebounce;

    internal static List<TileWindow> Tiles { get; } = [];

    internal static HashSet<string> OccupiedCells { get; } = new(StringComparer.Ordinal);

    internal static ProfileStore Store { get; private set; } = null!;

    internal static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        var sw = Stopwatch.StartNew();
        base.OnStartup(e);

        var autostart = e.Args.Contains(AutoStart.Argument, StringComparer.OrdinalIgnoreCase);
        var wantManager = e.Args.Contains("--manager", StringComparer.OrdinalIgnoreCase);

        _instance = SingleInstance.TryAcquire();
        if (_instance is null)
        {
            if (!autostart) SingleInstance.SignalShowManager();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            // Одна сломанная плитка не должна ронять остальные.
            Log.Error("Необработанное исключение", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error($"Фатальная ошибка: {args.ExceptionObject}");

        if (autostart) WaitForShell();

        try
        {
            AutoStart.MigrateLegacy(AppPaths.ExePath, AppPaths.BaseDir);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("Миграция автозапуска 1.x", ex);
        }

        Store = new ProfileStore(AppPaths.ProfilesDir);
        var profiles = Store.LoadAll();
        foreach (var p in profiles)
        {
            OpenTile(p);
        }

        _watcher = new ProfileWatcher(Store.RootDir, Dispatcher);
        _watcher.FilesChanged += (id, path) => FindTile(id)?.OnFilesChanged(path);
        _watcher.ConfigChanged += id => FindTile(id)?.OnConfigFileChanged();
        _watcher.ProfilesChanged += () => _manager?.Reload();
        _watcher.Overflow += () =>
        {
            foreach (var t in Tiles.ToList()) t.OnFilesChanged(null);
            _manager?.Reload();
        };
        _instance.ShowManagerRequested += () => Dispatcher.BeginInvoke(ShowManager);

        WallpaperBackdrop.Changed += () =>
        {
            foreach (var t in Tiles) t.UpdateBackdrop();
        };

        if (profiles.Count == 0 || wantManager)
        {
            ShowManager();
        }

        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            using var self = Process.GetCurrentProcess();
            var sinceProcessStart = DateTime.Now - self.StartTime;
            Log.Info(FormattableString.Invariant(
                $"Старт: плиток {Tiles.Count}, UI {sw.ElapsedMilliseconds} мс, от запуска процесса {sinceProcessStart.TotalMilliseconds:0} мс{(autostart ? ", автозапуск" : string.Empty)}"));
            MemoryTrim.Schedule(Dispatcher, TimeSpan.FromSeconds(4));
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        foreach (var t in Tiles.ToList()) t.FlushSave();
        _watcher?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    internal TileWindow? FindTile(string id) => Tiles.FirstOrDefault(t => t.Profile.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    internal TileWindow? OpenTile(Profile profile)
    {
        var existing = FindTile(profile.Id);
        if (existing is not null) return existing;
        try
        {
            var tile = new TileWindow(Store, profile, Store.Load(profile));
            Tiles.Add(tile);
            tile.Closed += (_, _) =>
            {
                Tiles.Remove(tile);
                _manager?.Reload();
                ShutdownIfIdle();
            };
            tile.Show();
            return tile;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Windows.Markup.XamlParseException)
        {
            Log.Error($"Не открылась плитка {profile.Id}", ex);
            return null;
        }
    }

    internal TileWindow? CreateTile(string name)
    {
        var profile = Store.Create(name);
        var tile = OpenTile(profile);
        _manager?.Reload();
        return tile;
    }

    /// <summary>
    /// Удаление плитки: содержимое выносится на рабочий стол в папку с именем плитки
    /// (ничего не пропадает), а сама папка профиля уходит в Корзину.
    /// </summary>
    internal void DeleteTile(Profile profile, string displayName, Window? owner)
    {
        var text = $"Удалить плитку «{displayName}»?\n\nВсё, что внутри, будет перенесено на рабочий стол в папку «{displayName}», а профиль плитки уйдёт в Корзину.";
        if (MessageBox.Show(owner ?? Current.MainWindow, text, "Plitka Widgets", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        FindTile(profile.Id)?.CloseWithoutSave();
        try
        {
            SpillToDesktop(profile, displayName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Не удалось вынести содержимое плитки {profile.Id} на рабочий стол", ex);
        }

        Store.DeleteToRecycleBin(profile);
        _manager?.Reload();
        ShutdownIfIdle();
    }

    internal void ShowManager()
    {
        if (_manager is null)
        {
            _manager = new ManagerWindow();
            _manager.Closed += (_, _) =>
            {
                _manager = null;
                MemoryTrim.Schedule(Dispatcher, TimeSpan.FromSeconds(3));
                ShutdownIfIdle();
            };
            _manager.Show();
        }

        if (_manager.WindowState == WindowState.Minimized) _manager.WindowState = WindowState.Normal;
        _manager.Activate();
    }

    internal void ExitAll()
    {
        foreach (var t in Tiles.ToList())
        {
            t.FlushSave();
            t.Close();
        }

        Shutdown();
    }

    /// <summary>Обои поменялись — все плитки перерисовывают фон (с защитой от пачки одинаковых сообщений).</summary>
    internal void NotifyWallpaperChanged()
    {
        _wallpaperDebounce ??= new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, _) =>
        {
            _wallpaperDebounce!.Stop();
            WallpaperBackdrop.Invalidate();
        }, Dispatcher);
        _wallpaperDebounce.Stop();
        _wallpaperDebounce.Start();
    }

    /// <summary>Сменилось разрешение / рабочая область — переставить плитки по сетке.</summary>
    internal void NotifyLayoutChanged()
    {
        _layoutDebounce ??= new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) =>
        {
            _layoutDebounce!.Stop();
            OccupiedCells.Clear();
            foreach (var t in Tiles) t.ReleaseCell();
            foreach (var t in Tiles) t.ResnapAfterLayoutChange();
            WallpaperBackdrop.Invalidate();
        }, Dispatcher);
        _layoutDebounce.Stop();
        _layoutDebounce.Start();
    }

    private void ShutdownIfIdle()
    {
        if (Tiles.Count == 0 && _manager is null)
        {
            Shutdown();
        }
    }

    private static void SpillToDesktop(Profile profile, string displayName)
    {
        if (!Directory.Exists(profile.FilesDir)) return;
        var entries = Directory.GetFileSystemEntries(profile.FilesDir);
        if (entries.Length == 0) return;

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var folder = Path.Combine(desktop, ProfileStore.SanitizeId(displayName));
        for (var i = 2; File.Exists(folder); i++)
        {
            folder = Path.Combine(desktop, $"{ProfileStore.SanitizeId(displayName)} ({i})");
        }

        Directory.CreateDirectory(folder);
        foreach (var src in entries)
        {
            var name = Path.GetFileName(src);
            var dest = Path.Combine(folder, name);
            for (var i = 2; File.Exists(dest) || Directory.Exists(dest); i++)
            {
                dest = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
            }

            if (Directory.Exists(src)) MoveDirectory(src, dest);
            else File.Move(src, dest);
        }
    }

    /// <summary>Directory.Move не умеет между дисками (профили на D:, рабочий стол на C:) — тогда копия + удаление.</summary>
    private static void MoveDirectory(string src, string dest)
    {
        if (string.Equals(Path.GetPathRoot(src), Path.GetPathRoot(dest), StringComparison.OrdinalIgnoreCase))
        {
            Directory.Move(src, dest);
            return;
        }

        CopyDirectory(src, dest);
        // Directory.Delete отказывается удалять read-only файлы и валит всю папку — снимаем атрибут.
        foreach (var file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(src, recursive: true);
    }

    private static void CopyDirectory(string src, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var file in Directory.EnumerateFiles(src))
        {
            File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), overwrite: false);
        }

        foreach (var dir in Directory.EnumerateDirectories(src))
        {
            CopyDirectory(dir, Path.Combine(dest, Path.GetFileName(dir)));
        }
    }

    /// <summary>
    /// При автозапуске Explorer запускает Run-записи уже после появления панели задач, поэтому обычно ждать не нужно.
    /// Подстраховка на случай медленного входа: ждём панель задач до 20 секунд, проверяя каждые 200 мс.
    /// Никаких фиксированных пауз, как 15 секунд в старом delayed_start.vbs.
    /// </summary>
    private static void WaitForShell()
    {
        var deadline = Environment.TickCount64 + 20_000;
        while (Win32.FindWindow("Shell_TrayWnd", null) == 0 && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(200);
        }
    }
}
