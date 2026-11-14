using PlitkaWidgets.Core;

namespace PlitkaWidgets.Core.Tests;

public sealed class ColorTextTests
{
    [Theory]
    [InlineData("#40000000", "#40000000")]
    [InlineData("#fff", "#FFFFFFFF")]
    [InlineData("8000", "#88000000")]
    [InlineData("#112233", "#FF112233")]
    public void Normalizes_valid_colors(string input, string expected)
        => Assert.Equal(expected, ColorText.NormalizeOr(input, "#00000000"));

    [Theory]
    [InlineData("#")] // так было в реальных config.json версии 1.x
    [InlineData("")]
    [InlineData(null)]
    [InlineData("#12345")]
    [InlineData("#GGHHII")]
    public void Falls_back_on_garbage(string? input)
        => Assert.Equal("#FFFFFFFF", ColorText.NormalizeOr(input, "#FFFFFFFF"));
}

public sealed class ProfileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "plitka-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Reads_legacy_v1_config_without_losing_settings()
    {
        // Реальный config.json из версии 1.x: кириллица в \u-экранировании, лишние поля тени, битый IconColor.
        var dir = Path.Combine(_root, "Игры");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "config.json"), """
            {
              "Name": "\u0418\u0433\u0440\u044B",
              "X": 1329.2800000000002,
              "Y": 16,
              "ExpandDirH": 1,
              "ExpandDirV": 0,
              "BgColor": "#36000000",
              "IconColor": "#",
              "GridMargin": 16,
              "GridGap": 10,
              "ShadowColor": "#FF000000",
              "ShadowOpacity": 0.5,
              "ShadowRadius": 10,
              "ShadowDepth": 3,
              "Backdrop": 2,
              "BlurRadius": 20
            }
            """);

        var store = new ProfileStore(_root);
        var profile = Assert.Single(store.LoadAll());
        var cfg = store.Load(profile);

        Assert.Equal("Игры", cfg.Name);
        Assert.Equal(1329.2800000000002, cfg.X);
        Assert.Equal(16, cfg.Y);
        Assert.Equal(1, cfg.ExpandDirH);
        Assert.Equal("#36000000", cfg.BgColor);
        Assert.Equal(TileConfig.DefaultIconColor, cfg.IconColor);
        Assert.Equal(20, cfg.BlurRadius);
    }

    [Fact]
    public void Save_roundtrips_and_writes_readable_cyrillic()
    {
        var store = new ProfileStore(_root);
        var p = store.Create("Браузеры");
        var cfg = store.Load(p);
        cfg.X = 42;
        cfg.BgColor = "#4D8B7CFF";
        store.Save(p, cfg);

        var text = File.ReadAllText(p.ConfigPath);
        Assert.Contains("Браузеры", text, StringComparison.Ordinal);
        Assert.False(File.Exists(p.ConfigPath + ".tmp"));

        var back = store.Load(p);
        Assert.Equal(42, back.X);
        Assert.Equal("#4D8B7CFF", back.BgColor);
    }

    [Fact]
    public void Broken_json_gives_defaults_instead_of_crash()
    {
        var dir = Path.Combine(_root, "Сломанная");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "config.json"), "{ это не json");
        var store = new ProfileStore(_root);
        var cfg = store.Load(Assert.Single(store.LoadAll()));
        Assert.Equal("Сломанная", cfg.Name);
        Assert.Equal(TileConfig.DefaultBgColor, cfg.BgColor);
    }

    [Fact]
    public void Create_makes_unique_ids()
    {
        var store = new ProfileStore(_root);
        var a = store.Create("VPN");
        var b = store.Create("VPN");
        Assert.NotEqual(a.Id, b.Id);
        Assert.True(Directory.Exists(b.FilesDir));
    }

    [Theory]
    [InlineData("Игры", "Игры")]
    [InlineData("a/b\\c:d", "a_b_c_d")]
    [InlineData("  .. ", "Плитка")]
    public void Sanitizes_ids(string name, string expected) => Assert.Equal(expected, ProfileStore.SanitizeId(name));
}

public sealed class GridLayoutTests
{
    private static readonly WorkArea FullHd = new(0, 0, 1920, 1032);

    [Fact]
    public void Edge_tiles_sit_exactly_on_margin()
    {
        var g = new GridLayout(FullHd, 16, 10);
        var (l0, t0) = g.PositionOf(new GridCell(0, 0));
        var (ln, tn) = g.PositionOf(new GridCell(g.Cols - 1, g.Rows - 1));
        Assert.Equal(16, l0, 3);
        Assert.Equal(16, t0, 3);
        Assert.Equal(1920 - 16 - GridLayout.TileSize, ln, 3);
        Assert.Equal(1032 - 16 - GridLayout.TileSize, tn, 3);
    }

    [Fact]
    public void Snaps_to_nearest_cell_and_clamps_offscreen()
    {
        var g = new GridLayout(FullHd, 16, 10);
        Assert.Equal(new GridCell(0, 0), g.CellAt(-500, -500));
        Assert.Equal(new GridCell(g.Cols - 1, g.Rows - 1), g.CellAt(5000, 5000));
        var (l, t) = g.PositionOf(new GridCell(3, 2));
        Assert.Equal(new GridCell(3, 2), g.CellAt(l + 20, t - 20));
    }

    [Fact]
    public void Finds_nearest_free_cell()
    {
        var g = new GridLayout(FullHd, 16, 10);
        var taken = new HashSet<GridCell> { new(0, 0) };
        var free = g.NearestFree(new GridCell(0, 0), taken.Contains);
        Assert.NotNull(free);
        Assert.NotEqual(new GridCell(0, 0), free.Value);
        Assert.True(Math.Abs(free.Value.Col) + Math.Abs(free.Value.Row) == 1);
    }

    [Fact]
    public void Keys_differ_between_monitors()
    {
        var a = new GridLayout(new WorkArea(0, 0, 1920, 1032), 16, 10);
        var b = new GridLayout(new WorkArea(1920, 0, 1920, 1032), 16, 10);
        Assert.NotEqual(a.KeyOf(new GridCell(0, 0)), b.KeyOf(new GridCell(0, 0)));
    }
}

public sealed class DropPlannerTests
{
    [Theory]
    [InlineData(@"C:\Games\game.exe", false, DropModifier.None, DropAction.Link)]
    [InlineData(@"C:\Docs\file.pdf", false, DropModifier.None, DropAction.Copy)]
    [InlineData(@"C:\Desktop\Steam.lnk", false, DropModifier.None, DropAction.Copy)]
    [InlineData(@"C:\Desktop\site.url", false, DropModifier.ForceLink, DropAction.Copy)]
    [InlineData(@"C:\Games", true, DropModifier.ForceCopy, DropAction.Link)]
    [InlineData(@"C:\Tools\tool.exe", false, DropModifier.ForceCopy, DropAction.Copy)]
    [InlineData(@"C:\Docs\file.pdf", false, DropModifier.ForceLink, DropAction.Link)]
    public void Follows_explorer_rules(string path, bool isDir, DropModifier mod, DropAction expected)
        => Assert.Equal(expected, DropPlanner.Decide(path, isDir, mod));

    [Fact]
    public void Never_overwrites_and_skips_own_items()
    {
        var target = @"C:\P\Files";
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\P\Files\a.pdf", @"C:\P\Files\a (2).pdf" };
        var plan = DropPlanner.Plan([@"C:\x\a.pdf", @"C:\y\a.pdf", @"C:\P\Files\b.lnk"], target, DropModifier.None, existing.Contains);

        Assert.Equal(@"C:\P\Files\a (3).pdf", plan[0].Destination);
        Assert.Equal(@"C:\P\Files\a (4).pdf", plan[1].Destination);
        Assert.Equal(DropAction.Skip, plan[2].Action);
    }
}

public sealed class AutoStartTests
{
    [Theory]
    [InlineData("\"D:\\Plitka\\PlitkaWidgets.exe\" --autostart", @"D:\Plitka\PlitkaWidgets.exe", true)]
    [InlineData("D:\\Plitka\\PlitkaWidgets.exe --autostart", @"d:\plitka\plitkawidgets.exe", true)]
    [InlineData("wscript.exe \"D:\\Plitka\\delayed_start.vbs\"", @"D:\Plitka\PlitkaWidgets.exe", false)]
    public void Detects_own_command(string cmd, string exe, bool expected) => Assert.Equal(expected, AutoStart.PointsTo(cmd, exe));

    [Fact]
    public void Command_is_quoted() => Assert.Equal("\"C:\\A B\\x.exe\" --autostart", AutoStart.CommandFor(@"C:\A B\x.exe"));
}
