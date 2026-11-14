using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PlitkaWidgets.Core;
using PlitkaWidgets.Interop;

namespace PlitkaWidgets.Services;

/// <summary>
/// Значки 48px из системного списка изображений оболочки.
///
/// Раньше значки доставались синхронно в UI-потоке при старте: 100 ярлыков = 100 обращений к оболочке,
/// а ярлык на игру с HDD будил диск и держал запуск по несколько секунд. Теперь:
///   1) один фоновый STA-поток достаёт значки, UI не ждёт;
///   2) готовые значки кэшируются PNG-файлами в %LOCALAPPDATA%\PlitkaWidgets\IconCache —
///      при следующем старте целевые exe вообще не трогаются;
///   3) в памяти один экземпляр на путь (мини-превью и развёрнутый вид делят его).
/// </summary>
internal static class IconService
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Memory = new(StringComparer.OrdinalIgnoreCase);
    private static readonly BlockingCollection<IconRequest> Queue = new();
    private static readonly Lazy<Thread> Worker = new(StartWorker);
    private static readonly Guid IidImageList = new("46EB5926-582E-4017-9FDF-E8998DAA0950");
    private static nint _imageList;

    public static void Request(string path, Dispatcher dispatcher, Action<ImageSource?> onReady)
    {
        if (Memory.TryGetValue(path, out var cached))
        {
            onReady(cached);
            return;
        }

        _ = Worker.Value;
        Queue.Add(new IconRequest(path, dispatcher, onReady));
    }

    /// <summary>Сбросить кэш для путей профиля (файл заменили — значок мог поменяться).</summary>
    public static void Forget(string path) => Memory.TryRemove(path, out _);

    private static Thread StartWorker()
    {
        var t = new Thread(Loop)
        {
            IsBackground = true,
            Name = "Plitka.Icons",
            Priority = ThreadPriority.BelowNormal,
        };
        t.SetApartmentState(ApartmentState.STA); // оболочка требует COM STA
        t.Start();
        return t;
    }

    private static void Loop()
    {
        PruneDiskCache();
        foreach (var req in Queue.GetConsumingEnumerable())
        {
            ImageSource? icon;
            if (!Memory.TryGetValue(req.Path, out icon))
            {
                icon = LoadOrExtract(req.Path);
                Memory[req.Path] = icon;
            }

            var result = icon;
            req.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => req.OnReady(result));
        }
    }

    private static ImageSource? LoadOrExtract(string path)
    {
        try
        {
            var cacheFile = CacheFileFor(path);
            if (cacheFile is not null && File.Exists(cacheFile))
            {
                var fromDisk = LoadPng(cacheFile);
                if (fromDisk is not null) return fromDisk;
            }

            var icon = Extract(path);
            if (icon is not null && cacheFile is not null)
            {
                SavePng(icon, cacheFile);
            }

            return icon;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException)
        {
            Log.Error($"Значок не получен: {path}", ex);
            return null;
        }
    }

    /// <summary>Ключ кэша: путь + дата изменения + размер. Изменили ярлык — значок пересоздастся.</summary>
    private static string? CacheFileFor(string path)
    {
        long stamp;
        long size;
        if (File.Exists(path))
        {
            var fi = new FileInfo(path);
            stamp = fi.LastWriteTimeUtc.Ticks;
            size = fi.Length;
        }
        else if (Directory.Exists(path))
        {
            stamp = Directory.GetLastWriteTimeUtc(path).Ticks;
            size = -1;
        }
        else
        {
            return null;
        }

        var key = Encoding.UTF8.GetBytes(FormattableString.Invariant($"{path.ToUpperInvariant()}|{stamp}|{size}|48"));
        var hash = SHA256.HashData(key).AsSpan(0, 16).ToArray();
        return Path.Combine(AppPaths.IconCacheDir, Convert.ToHexString(hash) + ".png");
    }

    private static BitmapSource? Extract(string path)
    {
        var info = default(Win32.SHFILEINFOW);
        var ok = Win32.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<Win32.SHFILEINFOW>(), Win32.SHGFI_SYSICONINDEX);
        if (ok == 0) return null;

        if (_imageList == 0)
        {
            var iid = IidImageList;
            if (Win32.SHGetImageList(Win32.SHIL_EXTRALARGE, ref iid, out _imageList) != 0) _imageList = 0;
        }

        if (_imageList == 0) return null;

        var hIcon = Win32.ImageList_GetIcon(_imageList, info.iIcon, Win32.ILD_TRANSPARENT);
        if (hIcon == 0) return null;
        try
        {
            var src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // Копия в обычный буфер: InteropBitmap держит GDI-ресурсы, нам нужен лёгкий замороженный битмап.
            var copy = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
            var wb = new WriteableBitmap(copy);
            wb.Freeze();
            return wb;
        }
        finally
        {
            Win32.DestroyIcon(hIcon);
        }
    }

    private static BitmapSource? LoadPng(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            var decoder = new PngBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            frame.Freeze();
            return frame;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException)
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }

            return null;
        }
    }

    private static void SavePng(BitmapSource icon, string file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var tmp = file + ".tmp";
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(icon));
            using (var fs = File.Create(tmp))
            {
                enc.Save(fs);
            }

            File.Move(tmp, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Не записался кэш значка", ex);
        }
    }

    /// <summary>Записи старше 90 дней удаляются — кэш не растёт бесконечно; нужные пересоздадутся при обращении.</summary>
    private static void PruneDiskCache()
    {
        try
        {
            if (!Directory.Exists(AppPaths.IconCacheDir)) return;
            var cutoff = DateTime.UtcNow.AddDays(-90);
            foreach (var file in Directory.EnumerateFiles(AppPaths.IconCacheDir))
            {
                var fi = new FileInfo(file);
                if (fi.Extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase) || fi.LastWriteTimeUtc < cutoff)
                {
                    fi.Delete();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Чистка кэша значков", ex);
        }
    }

    private readonly record struct IconRequest(string Path, Dispatcher Dispatcher, Action<ImageSource?> OnReady);
}
