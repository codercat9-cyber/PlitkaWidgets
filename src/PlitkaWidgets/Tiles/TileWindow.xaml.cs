using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using PlitkaWidgets.Core;
using PlitkaWidgets.Core.Native;
using PlitkaWidgets.Interop;
using PlitkaWidgets.Services;
using PlitkaWidgets.Windows;
using Path = System.IO.Path;

namespace PlitkaWidgets.Tiles;

/// <summary>
/// Одна плитка: 64×64 на рабочем столе, по клику раскрывается в папку со значками.
/// Сворачивается, когда фокус уходит в любое другое окно (событие Deactivated) — вместо
/// глобального хука мыши WH_MOUSE_LL из версии 1.x, который антивирусы видят как признак кейлоггера.
/// </summary>
public partial class TileWindow : Window
{
    private const double Collapsed = GridLayout.TileSize;
    private const double CellW = 76;
    private const double CellH = 88;
    private const double PadL = 14;
    private const double PadR = 10;
    private const double PadT = 12;
    private const double PadB = 12;
    private const double HeaderH = 42;
    private const double ScrollAllowance = 8;

    private readonly ProfileStore _store;
    private readonly List<TileItem> _items = [];
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _refreshTimer;

    private nint _hwnd;
    private bool _expanded;
    private bool _expandedDirty = true;
    private double _collapsedLeft;
    private double _collapsedTop;
    private string? _cellKey;
    private int _holdOpen;
    private bool _pressed;
    private Point _pressPoint;
    private DateTime _lastSelfSave = DateTime.MinValue;
    private ImageBrush? _backdropBrush;
    private SettingsWindow? _settings;
    private bool _closingWithoutSave;

    public TileWindow(ProfileStore store, Profile profile, TileConfig config)
    {
        _store = store;
        Profile = profile;
        Config = config;
        InitializeComponent();

        _saveTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(350), DispatcherPriority.Background, (_, _) => FlushSave(), Dispatcher);
        _saveTimer.Stop();
        _refreshTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) =>
        {
            _refreshTimer!.Stop();
            RefreshItems();
        }, Dispatcher);
        _refreshTimer.Stop();

        // Позиция из конфига ставится до создания окна, чтобы оно сразу появилось на своём мониторе.
        Left = config.X ?? 100;
        Top = config.Y ?? 100;

        Root.MouseLeftButtonDown += Root_MouseLeftButtonDown;
        Root.MouseMove += Root_MouseMove;
        Root.MouseLeftButtonUp += Root_MouseLeftButtonUp;
        DragEnter += OnDragEnterOver;
        DragOver += OnDragEnterOver;
        DragLeave += (_, _) => DropGlow.Opacity = 0;
        Drop += OnDrop;
        TileMenu.Opened += (_, _) =>
        {
            _holdOpen++;
            UpdateMenuChecks();
        };
        TileMenu.Closed += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _holdOpen = Math.Max(0, _holdOpen - 1));
        LocationChanged += (_, _) => UpdateBackdrop();
        SizeChanged += (_, _) => UpdateBackdrop();
        Loaded += OnLoaded;
    }

    public Profile Profile { get; }

    public TileConfig Config { get; private set; }

    public bool IsExpanded => _expanded;

    public int ItemCount => _items.Count;

    // ===================== Жизненный цикл =====================

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(_hwnd);
        source.AddHook(WndProc);
        if (source.CompositionTarget is { } target)
        {
            target.BackgroundColor = Colors.Transparent;
        }

        Win32.MakeToolWindow(_hwnd);

        // Нативный вид Windows 11: скруглённые углы и системная тень, без тёмной рамки и системного акрила
        // (у акрила фиксированный радиус размытия, поэтому плитка рисует стекло сама).
        var margins = new Win32.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        Win32.DwmExtendFrameIntoClientArea(_hwnd, ref margins);
        Win32.SetDwm(_hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, Win32.DWMWCP_ROUND);
        Win32.SetDwm(_hwnd, Win32.DWMWA_BORDER_COLOR, Win32.DWMWA_COLOR_NONE);
        Win32.SetDwm(_hwnd, Win32.DWMWA_SYSTEMBACKDROP_TYPE, Win32.DWMSBT_NONE);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyVisuals();
        SnapToGrid(Config.X is null || Config.Y is null);
        RefreshItems();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (_expanded && _holdOpen == 0)
        {
            Collapse();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _expanded && !NameBox.IsKeyboardFocusWithin)
        {
            Collapse();
            e.Handled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (!_closingWithoutSave) FlushSave();
        ReleaseCell();
        _settings?.Close();
        base.OnClosed(e);
    }

    public void CloseWithoutSave()
    {
        _closingWithoutSave = true;
        _saveTimer.Stop();
        Close();
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case Win32.WM_SETTINGCHANGE when wParam == Win32.SPI_SETDESKWALLPAPER:
                App.Current.NotifyWallpaperChanged();
                break;
            case Win32.WM_SETTINGCHANGE when wParam == Win32.SPI_SETWORKAREA:
            case Win32.WM_DISPLAYCHANGE:
                App.Current.NotifyLayoutChanged();
                break;
        }

        return 0;
    }

    // ===================== Конфиг и внешний вид =====================

    /// <summary>
    /// Применить стиль (из окна настроек или «ко всем плиткам»). Берутся только поля оформления:
    /// имя, позиция и направление раскрытия остаются свои.
    /// </summary>
    public void ApplyConfig(TileConfig style, bool save = true)
    {
        var next = Config.Clone();
        next.BgColor = style.BgColor;
        next.IconColor = style.IconColor;
        next.BlurRadius = style.BlurRadius;
        next.GridMargin = style.GridMargin;
        next.GridGap = style.GridGap;
        next.Normalize();
        var gridChanged = next.GridMargin != Config.GridMargin || next.GridGap != Config.GridGap;
        Config = next;
        ApplyVisuals();
        if (gridChanged && !_expanded) SnapToGrid(false);
        if (save) ScheduleSave();
    }

    private void ApplyVisuals()
    {
        TintLayer.Fill = Brush(Config.BgColor);
        var icon = Brush(Config.IconColor);
        FolderGlyph.Fill = icon;
        EmptyGlyph.Fill = icon;
        CollapsedTitle.Text = Config.Name;
        if (!NameBox.IsKeyboardFocusWithin) NameBox.Text = Config.Name;
        ToolTipService.SetToolTip(CollapsedView, Config.Name);
        UpdateBackdrop();
    }

    internal static SolidColorBrush Brush(string hex)
    {
        ColorText.TryParse(hex, out var a, out var r, out var g, out var b);
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>Сдвинуть «окошко» в размытых обоях под текущее положение окна.</summary>
    public void UpdateBackdrop()
    {
        if (_hwnd == 0) return;
        if (!Win32.GetWindowRect(_hwnd, out var wr)) return;
        var mi = Win32.MonitorOf(_hwnd);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var slice = WallpaperBackdrop.GetSlice(
            new Rect(wr.Left, wr.Top, wr.Width, wr.Height),
            new Rect(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Width, mi.rcMonitor.Height),
            Config.BlurRadius,
            dpi);
        if (slice is not { } s)
        {
            BackdropLayer.Fill = null;
            _backdropBrush = null;
            return;
        }

        if (_backdropBrush is null || !ReferenceEquals(_backdropBrush.ImageSource, s.Image))
        {
            _backdropBrush = new ImageBrush(s.Image)
            {
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Stretch = Stretch.Fill,
            };
            BackdropLayer.Fill = _backdropBrush;
        }

        _backdropBrush.Viewbox = s.Viewbox;
    }

    public void OnConfigFileChanged()
    {
        // Эхо собственного сохранения игнорируем, иначе плитка дёргается во время настройки.
        if ((DateTime.UtcNow - _lastSelfSave).TotalMilliseconds < 1500) return;
        var fresh = _store.Load(Profile);
        var posChanged = fresh.X != Config.X || fresh.Y != Config.Y;
        Config = fresh;
        ApplyVisuals();
        if (posChanged && !_expanded && fresh.X is { } x && fresh.Y is { } y)
        {
            Left = x;
            Top = y;
            SnapToGrid(false);
        }
    }

    public void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void FlushSave()
    {
        _saveTimer.Stop();
        if (_closingWithoutSave) return;
        try
        {
            if (!Directory.Exists(Profile.Dir)) return; // профиль удалили снаружи — не воскрешаем
            _lastSelfSave = DateTime.UtcNow;
            _store.Save(Profile, Config);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Не сохранился конфиг плитки {Profile.Id}", ex);
        }
    }

    // ===================== Сетка =====================

    private GridLayout CurrentLayout()
    {
        var mi = Win32.MonitorOf(_hwnd);
        var dpi = VisualTreeHelper.GetDpi(this);
        var area = new WorkArea(
            mi.rcWork.Left / dpi.DpiScaleX,
            mi.rcWork.Top / dpi.DpiScaleY,
            mi.rcWork.Width / dpi.DpiScaleX,
            mi.rcWork.Height / dpi.DpiScaleY);
        return new GridLayout(area, Config.GridMargin, Config.GridGap);
    }

    private void SnapToGrid(bool firstPlacement)
    {
        if (_hwnd == 0) return;
        var layout = CurrentLayout();
        var wanted = firstPlacement ? new GridCell(0, 0) : layout.CellAt(Left, Top);
        var cell = layout.NearestFree(wanted, c =>
        {
            var key = layout.KeyOf(c);
            return key != _cellKey && App.OccupiedCells.Contains(key);
        }) ?? wanted;

        ReleaseCell();
        _cellKey = layout.KeyOf(cell);
        App.OccupiedCells.Add(_cellKey);

        var (left, top) = layout.PositionOf(cell);
        Left = left;
        Top = top;
        if (Config.X != left || Config.Y != top)
        {
            Config.X = left;
            Config.Y = top;
            ScheduleSave();
        }
    }

    public void ReleaseCell()
    {
        if (_cellKey is not null)
        {
            App.OccupiedCells.Remove(_cellKey);
            _cellKey = null;
        }
    }

    public void ResnapAfterLayoutChange()
    {
        if (_expanded) Collapse();
        SnapToGrid(false);
    }

    // ===================== Мышь: перетаскивание и раскрытие =====================

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_expanded) return;
        _pressed = true;
        _pressPoint = e.GetPosition(this);
        Root.CaptureMouse();
    }

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _pressPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _pressPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _pressed = false;
        Root.ReleaseMouseCapture();
        try
        {
            DragMove(); // модальный цикл перетаскивания окна, возвращается после отпускания кнопки
        }
        catch (InvalidOperationException)
        {
            return;
        }

        SnapToGrid(false);
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_expanded)
        {
            // Клик по пустому месту раскрытой плитки сворачивает её (по значку — запускает, по имени — правка).
            if (e.OriginalSource is not TextBox && !IsInsideItem(e.OriginalSource as DependencyObject))
            {
                Collapse();
            }

            return;
        }

        if (!_pressed) return;
        _pressed = false;
        Root.ReleaseMouseCapture();
        Expand();
    }

    private static bool IsInsideItem(DependencyObject? d)
    {
        while (d is not null)
        {
            if (d is FrameworkElement { Tag: TileItem }) return true;
            if (d is System.Windows.Controls.Primitives.ScrollBar) return true;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }

        return false;
    }

    // ===================== Раскрытие / сворачивание =====================

    private static (int Cols, int Rows, bool Overflow) ExpandedGrid(int count)
    {
        var cols = count <= 9 ? 3 : 4;
        var rows = Math.Max(1, (int)Math.Ceiling(count / (double)cols));
        return (cols, Math.Min(rows, 4), rows > 4);
    }

    public void Expand()
    {
        if (_expanded) return;
        if (_expandedDirty) BuildExpanded();

        var (cols, rows, overflow) = ExpandedGrid(_items.Count);
        var w = PadL + (cols * CellW) + PadR + (overflow ? ScrollAllowance : 0);
        var h = PadT + HeaderH + (rows * CellH) + PadB;

        var mi = Win32.MonitorOf(_hwnd);
        var dpi = VisualTreeHelper.GetDpi(this);
        double wl = mi.rcWork.Left / dpi.DpiScaleX, wt = mi.rcWork.Top / dpi.DpiScaleY;
        double wr = mi.rcWork.Right / dpi.DpiScaleX, wb = mi.rcWork.Bottom / dpi.DpiScaleY;

        _collapsedLeft = Left;
        _collapsedTop = Top;
        var toLeft = Config.ExpandDirH == 1 || (Config.ExpandDirH == 0 && Left + (Collapsed / 2) > (wl + wr) / 2);
        var toUp = Config.ExpandDirV == 1 || (Config.ExpandDirV == 0 && Top + (Collapsed / 2) > (wt + wb) / 2);
        var left = toLeft ? Left + Collapsed - w : Left;
        var top = toUp ? Top + Collapsed - h : Top;
        // Раскрытая плитка не вылезает за край рабочей области.
        left = Math.Clamp(left, wl, Math.Max(wl, wr - w));
        top = Math.Clamp(top, wt, Math.Max(wt, wb - h));

        _expanded = true;
        CollapsedView.Visibility = Visibility.Collapsed;
        ExpandedView.Visibility = Visibility.Visible;
        ExpandedView.RenderTransformOrigin = new Point(toLeft ? 1 : 0, toUp ? 1 : 0);
        MoveResize(left, top, w, h);
        ItemsScroll.ScrollToTop();
        Activate();
        AnimateIn();
    }

    public void Collapse()
    {
        if (!_expanded) return;
        if (NameBox.IsKeyboardFocusWithin) CommitRename();
        _expanded = false;
        ExpandedView.Visibility = Visibility.Collapsed;
        CollapsedView.Visibility = Visibility.Visible;
        MoveResize(_collapsedLeft, _collapsedTop, Collapsed, Collapsed);
    }

    /// <summary>Одно перемещение+изменение размера вместо четырёх (Left, Top, Width, Height) — без промежуточных кадров.</summary>
    private void MoveResize(double left, double top, double width, double height)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        Width = width;
        Height = height;
        Win32.SetWindowPos(_hwnd, 0,
            (int)Math.Round(left * dpi.DpiScaleX), (int)Math.Round(top * dpi.DpiScaleY),
            (int)Math.Round(width * dpi.DpiScaleX), (int)Math.Round(height * dpi.DpiScaleY),
            Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        Left = left;
        Top = top;
    }

    private void AnimateIn()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(160);
        ExpandedView.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
        ExpandScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1, dur) { EasingFunction = ease });
        ExpandScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1, dur) { EasingFunction = ease });
    }

    // ===================== Содержимое =====================

    public void OnFilesChanged(string? changedPath)
    {
        if (changedPath is not null) IconService.Forget(changedPath);
        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    private void RefreshItems()
    {
        if (!Directory.Exists(Profile.Dir))
        {
            // Профиль удалили снаружи (Проводником) — плитка уходит вместе с ним.
            CloseWithoutSave();
            return;
        }

        Directory.CreateDirectory(Profile.FilesDir);
        _items.Clear();
        _items.AddRange(TileItem.Scan(Profile.FilesDir));

        MiniPreview.Children.Clear();
        foreach (var item in _items.Take(4))
        {
            var img = new Image { Width = 16, Height = 16, Margin = new Thickness(1.5) };
            MiniPreview.Children.Add(img);
            IconService.Request(item.Path, Dispatcher, src => img.Source = src);
        }

        EmptyGlyph.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = _items.Count == 0 ? string.Empty : _items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);

        _expandedDirty = true;
        if (_expanded)
        {
            // Количество могло поменяться — пересобрать и подогнать размер, не сворачивая.
            _expanded = false;
            Left = _collapsedLeft;
            Top = _collapsedTop;
            CollapsedView.Visibility = Visibility.Visible;
            ExpandedView.Visibility = Visibility.Collapsed;
            Expand();
        }
    }

    private void BuildExpanded()
    {
        ItemsPanel.Children.Clear();
        foreach (var item in _items)
        {
            ItemsPanel.Children.Add(BuildItem(item));
        }

        EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _expandedDirty = false;
    }

    private Border BuildItem(TileItem item)
    {
        var icon = new Image
        {
            Width = 40,
            Height = 40,
            Margin = new Thickness(0, 8, 0, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        IconService.Request(item.Path, Dispatcher, src => icon.Source = src);

        var label = new TextBlock
        {
            Text = item.Title,
            Foreground = Brushes.White,
            FontSize = 11,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = 30,
            LineHeight = 14,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Margin = new Thickness(4, 0, 4, 0),
        };

        var remove = new Button
        {
            Width = 18,
            Height = 18,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 2, 0),
            Visibility = Visibility.Hidden,
            ToolTip = "В корзину",
            Template = RemoveButtonTemplate(),
            Cursor = Cursors.Hand,
        };

        var stack = new StackPanel();
        stack.Children.Add(icon);
        stack.Children.Add(label);
        var grid = new Grid();
        grid.Children.Add(stack);
        grid.Children.Add(remove);

        var cell = new Border
        {
            Width = CellW - 4,
            Height = CellH - 4,
            Margin = new Thickness(2),
            CornerRadius = new CornerRadius(10),
            Background = Brushes.Transparent,
            Child = grid,
            Tag = item,
            Cursor = Cursors.Hand,
            ToolTip = item.FileName,
        };

        cell.MouseEnter += (_, _) =>
        {
            cell.Background = HoverBrush;
            remove.Visibility = Visibility.Visible;
        };
        cell.MouseLeave += (_, _) =>
        {
            cell.Background = Brushes.Transparent;
            remove.Visibility = Visibility.Hidden;
        };

        remove.Click += (_, e) =>
        {
            e.Handled = true;
            cell.IsEnabled = false;
            cell.Opacity = 0.4;
            var path = item.Path;
            Task.Run(() => RecycleBin.Send(path)).ContinueWith(_ => Dispatcher.BeginInvoke(RefreshItems), TaskScheduler.Default);
        };

        Point? down = null;
        cell.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(this);
        cell.MouseLeftButtonUp += (_, e) =>
        {
            if (down is null || e.OriginalSource is DependencyObject d && FindParent<Button>(d) is not null) return;
            down = null;
            e.Handled = true;
            Launch(item);
        };
        cell.MouseMove += (_, e) =>
        {
            if (down is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(p.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            down = null;
            DragOut(cell, item);
        };

        return cell;
    }

    private static readonly SolidColorBrush HoverBrush = CreateFrozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));

    private static SolidColorBrush CreateFrozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static ControlTemplate? _removeTemplate;

    private static ControlTemplate RemoveButtonTemplate()
    {
        if (_removeTemplate is not null) return _removeTemplate;
        var root = new FrameworkElementFactory(typeof(Grid));
        var circle = new FrameworkElementFactory(typeof(Ellipse));
        circle.SetValue(Shape.FillProperty, CreateFrozen(Color.FromArgb(0xE6, 0x3A, 0x3A, 0x44)));
        circle.SetValue(Shape.StrokeProperty, CreateFrozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
        circle.SetValue(Shape.StrokeThicknessProperty, 1.0);
        var cross = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        cross.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M0,0 L6,6 M6,0 L0,6"));
        cross.SetValue(Shape.StrokeProperty, Brushes.White);
        cross.SetValue(Shape.StrokeThicknessProperty, 1.5);
        cross.SetValue(Shape.StrokeStartLineCapProperty, PenLineCap.Round);
        cross.SetValue(Shape.StrokeEndLineCapProperty, PenLineCap.Round);
        cross.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cross.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        root.AppendChild(circle);
        root.AppendChild(cross);
        _removeTemplate = new ControlTemplate(typeof(Button)) { VisualTree = root };
        _removeTemplate.Seal();
        return _removeTemplate;
    }

    private static T? FindParent<T>(DependencyObject d)
        where T : DependencyObject
    {
        while (d is not null)
        {
            if (d is T t) return t;
            d = VisualTreeHelper.GetParent(d);
        }

        return null;
    }

    private void Launch(TileItem item)
    {
        try
        {
            Process.Start(new ProcessStartInfo(item.Path)
            {
                UseShellExecute = true,
                WorkingDirectory = item.IsDirectory ? item.Path : Path.GetDirectoryName(item.Path) ?? string.Empty,
            })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            // Отмена UAC или битый ярлык — не повод для окна с ошибкой.
            Log.Error($"Не запустилось {item.Path}", ex);
        }

        Collapse();
    }

    private void DragOut(Border cell, TileItem item)
    {
        _holdOpen++;
        try
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { item.Path });
            DragDrop.DoDragDrop(cell, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            Log.Error("Перетаскивание из плитки", ex);
        }
        finally
        {
            _holdOpen = Math.Max(0, _holdOpen - 1);
        }

        // Если Проводник переместил файл — он уже не наш. Сами ничего не удаляем.
        OnFilesChanged(null);
    }

    // ===================== Бросание файлов на плитку =====================

    private static DropModifier ModifierOf(DragDropKeyStates keys)
        => (keys & DragDropKeyStates.ControlKey) != 0 ? DropModifier.ForceCopy
         : (keys & DragDropKeyStates.AltKey) != 0 ? DropModifier.ForceLink
         : DropModifier.None;

    private void OnDragEnterOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var mod = ModifierOf(e.KeyStates);
        var allLinks = paths.All(p => DropPlanner.Decide(p, Directory.Exists(p), mod) == DropAction.Link);
        e.Effects = allLinks ? DragDropEffects.Link : DragDropEffects.Copy;
        DropGlow.Opacity = 1;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        DropGlow.Opacity = 0;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        var mod = ModifierOf(e.KeyStates);
        var target = Profile.FilesDir;
        e.Handled = true;

        // Копирование в фоне: большой файл не должен замораживать плитку.
        Task.Run(() =>
        {
            Directory.CreateDirectory(target);
            var plan = DropPlanner.Plan(paths, target, mod, p => File.Exists(p) || Directory.Exists(p));
            foreach (var step in plan)
            {
                try
                {
                    switch (step.Action)
                    {
                        case DropAction.Copy:
                            File.Copy(step.Source, step.Destination, overwrite: false);
                            break;
                        case DropAction.Link:
                            ShellLink.Create(step.Destination, step.Source);
                            break;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
                {
                    Log.Error($"Не добавилось {step.Source}", ex);
                }
            }
        }).ContinueWith(_ => Dispatcher.BeginInvoke(RefreshItems), TaskScheduler.Default);
    }

    // ===================== Переименование =====================

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitRename();
            Keyboard.ClearFocus();
            Root.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            NameBox.Text = Config.Name;
            Keyboard.ClearFocus();
            Root.Focus();
            e.Handled = true;
        }
    }

    private void NameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => CommitRename();

    private void CommitRename()
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0 || name == Config.Name)
        {
            NameBox.Text = Config.Name;
            return;
        }

        Config.Name = name;
        CollapsedTitle.Text = name;
        ToolTipService.SetToolTip(CollapsedView, name);
        ScheduleSave();
    }

    // ===================== Контекстное меню =====================

    private void UpdateMenuChecks()
    {
        MenuDirAuto.IsChecked = Config.ExpandDirH == 0 && Config.ExpandDirV == 0;
        MenuDirLeft.IsChecked = Config.ExpandDirH == 1;
        MenuDirRight.IsChecked = Config.ExpandDirH == 2;
        MenuDirUp.IsChecked = Config.ExpandDirV == 1;
        MenuDirDown.IsChecked = Config.ExpandDirV == 2;
    }

    private void MenuDir_Click(object sender, RoutedEventArgs e)
    {
        switch ((sender as MenuItem)?.Tag as string)
        {
            case "auto":
                Config.ExpandDirH = 0;
                Config.ExpandDirV = 0;
                break;
            case "left":
                Config.ExpandDirH = Config.ExpandDirH == 1 ? 0 : 1;
                break;
            case "right":
                Config.ExpandDirH = Config.ExpandDirH == 2 ? 0 : 2;
                break;
            case "up":
                Config.ExpandDirV = Config.ExpandDirV == 1 ? 0 : 1;
                break;
            case "down":
                Config.ExpandDirV = Config.ExpandDirV == 2 ? 0 : 2;
                break;
        }

        ScheduleSave();
    }

    private void MenuSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_settings is not null)
        {
            _settings.Activate();
            return;
        }

        _holdOpen++;
        _settings = new SettingsWindow(this);
        _settings.Closed += (_, _) =>
        {
            _settings = null;
            _holdOpen = Math.Max(0, _holdOpen - 1);
            MemoryTrim.Schedule(Dispatcher, TimeSpan.FromSeconds(3));
        };
        _settings.Show();
    }

    private void MenuRename_Click(object sender, RoutedEventArgs e)
    {
        Expand();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        });
    }

    private void MenuOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Profile.FilesDir);
        Process.Start(new ProcessStartInfo(Profile.FilesDir) { UseShellExecute = true })?.Dispose();
    }

    private void MenuManager_Click(object sender, RoutedEventArgs e) => App.Current.ShowManager();

    private void MenuHide_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuDelete_Click(object sender, RoutedEventArgs e)
    {
        _holdOpen++;
        try
        {
            App.Current.DeleteTile(Profile, Config.Name, this);
        }
        finally
        {
            _holdOpen = Math.Max(0, _holdOpen - 1);
        }
    }
}
