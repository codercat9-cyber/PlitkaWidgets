using System.Globalization;

namespace PlitkaWidgets.Core;

/// <summary>Разбор и нормализация цветов вида #RGB, #ARGB, #RRGGBB, #AARRGGBB.</summary>
public static class ColorText
{
    public static bool TryParse(string? text, out byte a, out byte r, out byte g, out byte b)
    {
        a = r = g = b = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();
        if (s[0] == '#') s = s[1..];
        foreach (var ch in s)
        {
            if (!char.IsAsciiHexDigit(ch)) return false;
        }

        switch (s.Length)
        {
            case 3:
                a = 0xFF; r = Dup(s[0]); g = Dup(s[1]); b = Dup(s[2]);
                return true;
            case 4:
                a = Dup(s[0]); r = Dup(s[1]); g = Dup(s[2]); b = Dup(s[3]);
                return true;
            case 6:
                a = 0xFF; r = Byte(s, 0); g = Byte(s, 2); b = Byte(s, 4);
                return true;
            case 8:
                a = Byte(s, 0); r = Byte(s, 2); g = Byte(s, 4); b = Byte(s, 6);
                return true;
            default:
                return false;
        }
    }

    public static string Format(byte a, byte r, byte g, byte b)
        => string.Create(CultureInfo.InvariantCulture, $"#{a:X2}{r:X2}{g:X2}{b:X2}");

    public static string NormalizeOr(string? text, string fallback)
        => TryParse(text, out var a, out var r, out var g, out var b) ? Format(a, r, g, b) : fallback;

    private static byte Byte(string s, int i) => byte.Parse(s.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static byte Dup(char c)
    {
        var v = byte.Parse(c.ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (byte)((v << 4) | v);
    }
}
