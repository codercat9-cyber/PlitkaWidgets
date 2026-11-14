using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;
using PlitkaWidgets.Core;
using PlitkaWidgets.Tiles;

namespace PlitkaWidgets.Windows;

/// <summary>Менеджер: создать плитку, показать скрытую, открыть папку, удалить, включить автозапуск.</summary>
public partial class ManagerWindow : Window
{
    private static readonly Geometry FolderGeometry = Geometry.Parse(
        "M10,4 L4,4 C2.89,4 2,4.89 2,6 L2,18 A2,2 0 0 0 4,20 L20,20 A2,2 0 0 0 22,18 L22,8 C22,6.89 21.1,6 20,6 L12,6 Z");

    private bool _loading;

    public ManagerWindow()
    {
        InitializeComponent();
        WindowChrome.ApplyDarkMica(this);
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/plitka.ico"));
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = v is null ? string.Empty : $"v{v.Major}.{v.Minor}.{v.Build}";

        _loading = true;
        AutoStartSwitch.IsChecked = SafeIsAutoStart();
        _loading = false;

        Reload();
        Loaded += (_, _) => NewName.Focus();
    }

    public void Reload()
    {
        List.Children.Clear();
        var profiles = App.Store.LoadAll();
        ListTitle.Text = profiles.Count == 0 ? "ПЛИТКИ" : $"ПЛИТКИ · {profiles.Count}";

        if (profiles.Count == 0)
        {
            List.Children.Add(new TextBlock
            {
                Text = "Пока ни одной плитки. Впиши название сверху и нажми «Создать» — плитка появится на рабочем столе, перетаскивай на неё ярлыки и папки.",
                Style = (Style)FindResource("Hint"),
                Margin = new Thickness(2, 4, 2, 0),
            });
            return;
        }

        foreach (var profile in profiles)
        {
            List.Children.Add(BuildRow(profile));
        }
    }

    private Border BuildRow(Profile profile)
    {
        var tile = App.Current.FindTile(profile.Id);
        var cfg = tile?.Config ?? App.Store.Load(profile);
        var count = tile?.ItemCount ?? CountItems(profile);

        var swatch = new Grid { Width = 40, Height = 40, Margin = new Thickness(0, 0, 14, 0) };
        swatch.Children.Add(new Border { CornerRadius = new CornerRadius(9), Background = (Brush)FindResource("Surface2") });
        swatch.Children.Add(new Border { CornerRadius = new CornerRadius(9), Background = TileWindow.Brush(cfg.BgColor), BorderBrush = (Brush)FindResource("Stroke"), BorderThickness = new Thickness(1) });
        swatch.Children.Add(new ShapePath { Data = FolderGeometry, Fill = TileWindow.Brush(cfg.IconColor), Width = 18, Height = 18, Stretch = Stretch.Uniform });

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock { Text = cfg.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        info.Children.Add(new TextBlock
        {
            Text = $"{Plural(count, "элемент", "элемента", "элементов")} · {(tile is null ? "скрыта" : "на рабочем столе")}",
            FontSize = 12,
            Foreground = (Brush)FindResource("TextDim"),
            Margin = new Thickness(0, 2, 0, 0),
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (tile is null)
        {
            buttons.Children.Add(MakeButton("Показать", "AccentButton", () =>
            {
                App.Current.OpenTile(profile);
                Reload();
            }));
        }
        else
        {
            buttons.Children.Add(MakeButton("Найти", null, () =>
            {
                tile.Expand();
            }));
        }

        buttons.Children.Add(MakeButton("Папка", null, () =>
        {
            Directory.CreateDirectory(profile.FilesDir);
            Process.Start(new ProcessStartInfo(profile.FilesDir) { UseShellExecute = true })?.Dispose();
        }));
        buttons.Children.Add(MakeButton("Удалить", "DangerButton", () => App.Current.DeleteTile(profile, cfg.Name, this)));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(info, 1);
        Grid.SetColumn(buttons, 2);
        grid.Children.Add(swatch);
        grid.Children.Add(info);
        grid.Children.Add(buttons);

        return new Border
        {
            Style = (Style)FindResource("Card"),
            Margin = new Thickness(0, 0, 0, 8),
            Padding = new Thickness(12, 10, 10, 10),
            Child = grid,
        };
    }

    private Button MakeButton(string text, string? style, Action click)
    {
        var b = new Button { Content = text, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(12, 6, 12, 6) };
        if (style is not null) b.Style = (Style)FindResource(style);
        b.Click += (_, _) => click();
        return b;
    }

    private static int CountItems(Profile profile)
    {
        try
        {
            return Directory.Exists(profile.FilesDir)
                ? new DirectoryInfo(profile.FilesDir).EnumerateFileSystemInfos()
                    .Count(e => (e.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static string Plural(int n, string one, string few, string many)
    {
        var n10 = n % 10;
        var n100 = n % 100;
        var word = n10 == 1 && n100 != 11 ? one : n10 is >= 2 and <= 4 && n100 is < 12 or > 14 ? few : many;
        return n.ToString(CultureInfo.InvariantCulture) + " " + word;
    }

    private void Create_Click(object sender, RoutedEventArgs e) => CreateFromInput();

    private void NewName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CreateFromInput();
            e.Handled = true;
        }
    }

    private void NewName_TextChanged(object sender, TextChangedEventArgs e)
        => NewNameHint.Visibility = NewName.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void CreateFromInput()
    {
        var name = NewName.Text.Trim();
        if (name.Length == 0)
        {
            NewName.Focus();
            return;
        }

        try
        {
            App.Current.CreateTile(name);
            NewName.Text = string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Не создалась плитка", ex);
            MessageBox.Show(this, "Не получилось создать папку плитки: " + ex.Message, "Plitka Widgets", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static bool SafeIsAutoStart()
    {
        try
        {
            return AutoStart.IsEnabled(AppPaths.ExePath);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("Чтение автозапуска", ex);
            return false;
        }
    }

    private void AutoStart_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        try
        {
            if (AutoStartSwitch.IsChecked == true) AutoStart.Enable(AppPaths.ExePath);
            else AutoStart.Disable();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("Изменение автозапуска", ex);
            MessageBox.Show(this, "Не удалось изменить автозапуск: " + ex.Message, "Plitka Widgets", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        _loading = true;
        AutoStartSwitch.IsChecked = SafeIsAutoStart();
        _loading = false;
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => App.Current.ExitAll();
}
