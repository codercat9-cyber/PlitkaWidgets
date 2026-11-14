using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PlitkaWidgets.Core;
using PlitkaWidgets.Tiles;

namespace PlitkaWidgets.Windows;

/// <summary>Настройки вида одной плитки. Всё применяется вживую; «Сбросить» возвращает состояние на момент открытия.</summary>
public partial class SettingsWindow : Window
{
    private static readonly (string Hex, string Name)[] BgPresets =
    [
        ("#40000000", "Дымчатое стекло"),
        ("#66101018", "Графит"),
        ("#33FFFFFF", "Иней"),
        ("#4D8B7CFF", "Лаванда"),
        ("#4D3A86FF", "Синий"),
        ("#4D00B894", "Мята"),
        ("#4DFF6B6B", "Коралл"),
        ("#4DFFB020", "Янтарь"),
        ("#4DE84393", "Малина"),
        ("#00000000", "Чистое стекло"),
    ];

    private static readonly (string Hex, string Name)[] IconPresets =
    [
        ("#FFFFFFFF", "Белый"),
        ("#FFD9D9E0", "Серебро"),
        ("#FF8B7CFF", "Лаванда"),
        ("#FF6EC1FF", "Небо"),
        ("#FF5BE3A8", "Мята"),
        ("#FFFFD166", "Солнце"),
        ("#FFFF8A8A", "Коралл"),
    ];

    private readonly TileWindow _tile;
    private readonly TileConfig _original;
    private readonly TileConfig _working;
    private bool _loading;

    public SettingsWindow(TileWindow tile)
    {
        _tile = tile;
        _original = tile.Config.Clone();
        _working = tile.Config.Clone();
        InitializeComponent();
        WindowChrome.ApplyDarkMica(this);
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/plitka.ico"));
        BuildSwatches(BgSwatches, BgPresets, hex => SetBg(hex, updateHex: true));
        BuildSwatches(IconSwatches, IconPresets, hex => SetIcon(hex, updateHex: true));
        LoadFrom(_working);
    }

    private void LoadFrom(TileConfig cfg)
    {
        _loading = true;
        TitleText.Text = cfg.Name;
        Title = $"Настройки — {cfg.Name}";
        BgHex.Text = cfg.BgColor;
        SetSlidersFromHex(cfg.BgColor);
        IconHex.Text = cfg.IconColor;
        Blur.Value = cfg.BlurRadius;
        GridMargin.Value = cfg.GridMargin;
        GridGap.Value = cfg.GridGap;
        _loading = false;
        UpdateLabels();
        HighlightSwatches();
    }

    private void Push()
    {
        if (_loading) return;
        _tile.ApplyConfig(_working.Clone());
        HighlightSwatches();
    }

    // ----- фон -----

    private void SetBg(string hex, bool updateHex)
    {
        _working.BgColor = ColorText.NormalizeOr(hex, _working.BgColor);
        _loading = true;
        if (updateHex) BgHex.Text = _working.BgColor;
        SetSlidersFromHex(_working.BgColor);
        _loading = false;
        UpdateLabels();
        Push();
    }

    private void SetSlidersFromHex(string hex)
    {
        if (!ColorText.TryParse(hex, out var a, out var r, out var g, out var b)) return;
        BgA.Value = a;
        BgR.Value = r;
        BgG.Value = g;
        BgB.Value = b;
    }

    private void BgSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || BgA is null || BgR is null || BgG is null || BgB is null) return;
        _working.BgColor = ColorText.Format((byte)BgA.Value, (byte)BgR.Value, (byte)BgG.Value, (byte)BgB.Value);
        _loading = true;
        BgHex.Text = _working.BgColor;
        _loading = false;
        UpdateLabels();
        Push();
    }

    private void BgHex_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        if (ColorText.TryParse(BgHex.Text, out _, out _, out _, out _)) SetBg(BgHex.Text, updateHex: false);
    }

    private void BgPick_Click(object sender, RoutedEventArgs e)
    {
        ColorText.TryParse(_working.BgColor, out var a, out var r, out var g, out var b);
        if (ColorDialog.Pick(this, Color.FromArgb(a, r, g, b)) is { } c)
        {
            SetBg(ColorText.Format(c.A, c.R, c.G, c.B), updateHex: true);
        }
    }

    // ----- значок -----

    private void SetIcon(string hex, bool updateHex)
    {
        _working.IconColor = ColorText.NormalizeOr(hex, _working.IconColor);
        if (updateHex)
        {
            _loading = true;
            IconHex.Text = _working.IconColor;
            _loading = false;
        }

        Push();
    }

    private void IconHex_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        if (ColorText.TryParse(IconHex.Text, out _, out _, out _, out _)) SetIcon(IconHex.Text, updateHex: false);
    }

    private void IconPick_Click(object sender, RoutedEventArgs e)
    {
        ColorText.TryParse(_working.IconColor, out var a, out var r, out var g, out var b);
        if (ColorDialog.Pick(this, Color.FromArgb(a, r, g, b)) is { } c)
        {
            SetIcon(ColorText.Format(c.A, c.R, c.G, c.B), updateHex: true);
        }
    }

    // ----- стекло и сетка -----

    private void Blur_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _working.BlurRadius = Math.Round(Blur.Value);
        UpdateLabels();
        Push();
    }

    private void Grid_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || GridMargin is null || GridGap is null) return;
        _working.GridMargin = Math.Round(GridMargin.Value);
        _working.GridGap = Math.Round(GridGap.Value);
        UpdateLabels();
        Push();
    }

    private void UpdateLabels()
    {
        if (BgALabel is null) return;
        var ci = CultureInfo.InvariantCulture;
        BgALabel.Text = ((int)Math.Round(BgA.Value / 255 * 100)).ToString(ci) + "%";
        BgRLabel.Text = ((int)BgR.Value).ToString(ci);
        BgGLabel.Text = ((int)BgG.Value).ToString(ci);
        BgBLabel.Text = ((int)BgB.Value).ToString(ci);
        BlurLabel.Text = ((int)Blur.Value).ToString(ci);
        GridMarginLabel.Text = ((int)GridMargin.Value).ToString(ci);
        GridGapLabel.Text = ((int)GridGap.Value).ToString(ci);
    }

    // ----- пресеты -----

    private static void BuildSwatches(WrapPanel panel, (string Hex, string Name)[] presets, Action<string> apply)
    {
        foreach (var (hex, name) in presets)
        {
            ColorText.TryParse(hex, out var a, out var r, out var g, out var b);
            var fill = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            fill.Freeze();
            var swatch = new Border
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = name,
                Tag = hex,
                // Шашечка под цветом, чтобы было видно прозрачность.
                Background = Checker,
                Child = new Border { CornerRadius = new CornerRadius(12), Background = fill, Margin = new Thickness(1) },
            };
            swatch.MouseLeftButtonUp += (_, _) => apply(hex);
            panel.Children.Add(swatch);
        }
    }

    private static readonly Brush Checker = CreateChecker();

    private static DrawingBrush CreateChecker()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x60)), null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
        var dark = new GeometryGroup();
        dark.Children.Add(new RectangleGeometry(new Rect(0, 0, 4, 4)));
        dark.Children.Add(new RectangleGeometry(new Rect(4, 4, 4, 4)));
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x38)), null, dark));
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 8, 8),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }

    private void HighlightSwatches()
    {
        var accent = (Brush)FindResource("Accent");
        foreach (Border s in BgSwatches.Children)
        {
            s.BorderBrush = string.Equals((string)s.Tag, _working.BgColor, StringComparison.OrdinalIgnoreCase) ? accent : Brushes.Transparent;
        }

        foreach (Border s in IconSwatches.Children)
        {
            s.BorderBrush = string.Equals((string)s.Tag, _working.IconColor, StringComparison.OrdinalIgnoreCase) ? accent : Brushes.Transparent;
        }
    }

    // ----- кнопки -----

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _working.BgColor = _original.BgColor;
        _working.IconColor = _original.IconColor;
        _working.BlurRadius = _original.BlurRadius;
        _working.GridMargin = _original.GridMargin;
        _working.GridGap = _original.GridGap;
        LoadFrom(_working);
        _tile.ApplyConfig(_working.Clone());
    }

    private void ApplyAll_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Применить цвет, стекло и сетку этой плитки ко всем плиткам?", "Plitka Widgets",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        foreach (var profile in App.Store.LoadAll())
        {
            var open = App.Current.FindTile(profile.Id);
            var cfg = open?.Config.Clone() ?? App.Store.Load(profile);
            cfg.BgColor = _working.BgColor;
            cfg.IconColor = _working.IconColor;
            cfg.BlurRadius = _working.BlurRadius;
            cfg.GridMargin = _working.GridMargin;
            cfg.GridGap = _working.GridGap;
            if (open is not null)
            {
                open.ApplyConfig(cfg);
            }
            else
            {
                try
                {
                    App.Store.Save(profile, cfg.Normalize());
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Error($"Не сохранился конфиг {profile.Id}", ex);
                }
            }
        }
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        _tile.FlushSave();
        Close();
    }
}
