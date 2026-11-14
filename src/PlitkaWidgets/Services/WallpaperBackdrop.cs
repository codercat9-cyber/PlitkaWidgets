using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PlitkaWidgets.Core;

namespace PlitkaWidgets.Services;

/// <summary>Кусок размытых обоев для конкретной плитки.</summary>
internal readonly record struct BackdropSlice(BitmapSource Image, Rect Viewbox);

/// <summary>
/// «Стекло как в iOS»: размытый кусок обоев под плиткой.
///
/// Было: каждая плитка держала полноразмерные обои и вешала на них WPF BlurEffect —
/// GPU пересчитывал гаусс по всем окнам на каждой перерисовке.
/// Стало: обои декодируются сразу в уменьшенном виде, размываются один раз на CPU (несколько мс)
/// и одна маленькая картинка (~0.5 МБ) делится между всеми плитками. Разница на глаз — ноль:
/// после размытия мелких деталей нет, а апскейл размытой картинки выглядит идентично.
/// </summary>
internal static class WallpaperBackdrop
{
    private static readonly Dictionary<string, BitmapSource?> Cache = new(StringComparer.Ordinal);
    private static WallpaperInfo? _info;

    /// <summary>Вызывается при смене обоев (WM_SETTINGCHANGE / SPI_SETDESKWALLPAPER) и смене разрешения.</summary>
    public static event Action? Changed;

    public static void Invalidate()
    {
        Cache.Clear();
        _info = null;
        Changed?.Invoke();
    }

    /// <param name="windowPx">Прямоугольник окна в физических пикселях.</param>
    /// <param name="monitorPx">Прямоугольник монитора в физических пикселях.</param>
    /// <param name="blurRadius">Радиус размытия из настроек (как у старого BlurEffect, в DIP).</param>
    /// <param name="dpiScale">Масштаб монитора (1.0 = 100%).</param>
    public static BackdropSlice? GetSlice(Rect windowPx, Rect monitorPx, double blurRadius, double dpiScale)
    {
        var info = _info ??= WallpaperInfo.Read();
        if (info is null || monitorPx.Width <= 0 || monitorPx.Height <= 0) return null;

        var placement = Place(info, monitorPx);
        if (placement.Width <= 0 || placement.Height <= 0) return null;

        // Гаусс WPF BlurEffect с радиусом R ≈ сигма R/3 (ядро захватывает ±R). Радиус задан в DIP.
        var sigmaPx = Math.Max(0, blurRadius) * dpiScale / 3.0;
        // Чем сильнее размытие, тем мельче можно декодировать: в уменьшенной картинке сигма держится около 3 px.
        var scale = Math.Clamp((int)Math.Floor(sigmaPx / 3.0), 1, 8);
        var decodeWidth = Math.Max(16, (int)Math.Round(placement.Width / scale));
        var sigmaDecoded = sigmaPx * decodeWidth / placement.Width;

        var key = FormattableString.Invariant($"{info.Path}|{info.Stamp}|{decodeWidth}|{Math.Round(sigmaDecoded, 1)}");
        if (!Cache.TryGetValue(key, out var image))
        {
            image = Build(info, decodeWidth, sigmaDecoded);
            Cache[key] = image;
        }

        if (image is null) return null;

        var viewbox = new Rect(
            (windowPx.X - placement.X) / placement.Width,
            (windowPx.Y - placement.Y) / placement.Height,
            windowPx.Width / placement.Width,
            windowPx.Height / placement.Height);
        return new BackdropSlice(image, viewbox);
    }

    /// <summary>Где на мониторе лежит картинка обоев с учётом режима «Заполнение/Растянуть/Вписать/По центру».</summary>
    private static Rect Place(WallpaperInfo info, Rect mon)
    {
        double iw = info.PixelWidth, ih = info.PixelHeight;
        switch (info.Style)
        {
            case WallpaperStyle.Stretch:
                return mon;
            case WallpaperStyle.Fit:
            {
                var k = Math.Min(mon.Width / iw, mon.Height / ih);
                return Centered(mon, iw * k, ih * k);
            }

            case WallpaperStyle.Center:
                return Centered(mon, iw, ih);
            default: // Fill, Span, Tile — «заполнение» с обрезкой по центру
            {
                var k = Math.Max(mon.Width / iw, mon.Height / ih);
                return Centered(mon, iw * k, ih * k);
            }
        }
    }

    private static Rect Centered(Rect mon, double w, double h)
        => new(mon.X + ((mon.Width - w) / 2), mon.Y + ((mon.Height - h) / 2), w, h);

    private static BitmapSource? Build(WallpaperInfo info, int decodeWidth, double sigma)
    {
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(info.Path);
            bi.DecodePixelWidth = decodeWidth; // WIC декодирует сразу в нужном размере — полноразмерный битмап не создаётся
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.IgnoreImageCache;
            bi.EndInit();

            var conv = new FormatConvertedBitmap(bi, PixelFormats.Pbgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            var stride = w * 4;
            var pixels = new byte[stride * h];
            conv.CopyPixels(pixels, stride, 0);

            if (sigma >= 0.5)
            {
                BoxBlur.Apply(pixels, w, h, sigma);
            }

            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            result.Freeze();
            return result;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or ArgumentException or InvalidOperationException)
        {
            Log.Error($"Не удалось подготовить обои {info.Path}", ex);
            return null;
        }
    }

    private enum WallpaperStyle
    {
        Fill,
        Fit,
        Stretch,
        Center,
        Tile,
        Span,
    }

    private sealed record WallpaperInfo(string Path, long Stamp, int PixelWidth, int PixelHeight, WallpaperStyle Style)
    {
        public static WallpaperInfo? Read()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
                if (key?.GetValue("WallPaper") is not string path || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    return null;
                }

                var style = ParseStyle(key.GetValue("WallpaperStyle") as string, key.GetValue("TileWallpaper") as string);
                var stamp = File.GetLastWriteTimeUtc(path).Ticks;

                // Только заголовок файла: размеры без декодирования пикселей.
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                var frame = decoder.Frames[0];
                return new WallpaperInfo(path, stamp, frame.PixelWidth, frame.PixelHeight, style);
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or FileFormatException)
            {
                Log.Error("Не удалось прочитать обои рабочего стола", ex);
                return null;
            }
        }

        private static WallpaperStyle ParseStyle(string? style, string? tile)
        {
            if (tile == "1") return WallpaperStyle.Tile;
            return style switch
            {
                "2" => WallpaperStyle.Stretch,
                "6" => WallpaperStyle.Fit,
                "22" => WallpaperStyle.Span,
                "0" => WallpaperStyle.Center,
                _ => WallpaperStyle.Fill, // "10" и всё неизвестное
            };
        }
    }
}
