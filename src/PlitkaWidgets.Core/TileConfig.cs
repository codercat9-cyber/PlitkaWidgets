using System.Text.Json.Serialization;

namespace PlitkaWidgets.Core;

/// <summary>
/// Настройки одной плитки. Имена свойств совпадают с config.json версии 1.x,
/// поэтому старые профили читаются без миграции.
/// </summary>
public sealed class TileConfig
{
    public const string DefaultBgColor = "#40000000";
    public const string DefaultIconColor = "#FFFFFFFF";
    public const double DefaultGridMargin = 16;
    public const double DefaultGridGap = 10;
    public const double DefaultBlurRadius = 20;
    public const double MaxBlurRadius = 60;

    public string Name { get; set; } = "Плитка";

    /// <summary>Позиция свёрнутой плитки (DIP). null — ещё не размещалась.</summary>
    public double? X { get; set; }

    public double? Y { get; set; }

    /// <summary>0 — авто, 1 — влево, 2 — вправо.</summary>
    public int ExpandDirH { get; set; }

    /// <summary>0 — авто, 1 — вверх, 2 — вниз.</summary>
    public int ExpandDirV { get; set; }

    public string BgColor { get; set; } = DefaultBgColor;

    public string IconColor { get; set; } = DefaultIconColor;

    public double GridMargin { get; set; } = DefaultGridMargin;

    public double GridGap { get; set; } = DefaultGridGap;

    public double BlurRadius { get; set; } = DefaultBlurRadius;

    /// <summary>Приводит значения из файла (в том числе битые) к допустимым.</summary>
    public TileConfig Normalize()
    {
        Name = string.IsNullOrWhiteSpace(Name) ? "Плитка" : Name.Trim();
        if (X is { } x && !double.IsFinite(x)) X = null;
        if (Y is { } y && !double.IsFinite(y)) Y = null;
        ExpandDirH = ExpandDirH is >= 0 and <= 2 ? ExpandDirH : 0;
        ExpandDirV = ExpandDirV is >= 0 and <= 2 ? ExpandDirV : 0;
        BgColor = ColorText.NormalizeOr(BgColor, DefaultBgColor);
        IconColor = ColorText.NormalizeOr(IconColor, DefaultIconColor);
        GridMargin = Clamp(GridMargin, 0, 100, DefaultGridMargin);
        GridGap = Clamp(GridGap, 0, 50, DefaultGridGap);
        BlurRadius = Clamp(BlurRadius, 0, MaxBlurRadius, DefaultBlurRadius);
        return this;
    }

    public TileConfig Clone() => (TileConfig)MemberwiseClone();

    private static double Clamp(double v, double min, double max, double fallback)
        => double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TileConfig))]
internal sealed partial class ConfigJsonContext : JsonSerializerContext;
