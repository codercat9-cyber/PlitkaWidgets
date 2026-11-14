namespace PlitkaWidgets.Services;

/// <summary>
/// Гауссово размытие тремя проходами box-blur (теорема о центральной предельной: 3 бокса ≈ гаусс).
/// O(пикселей) независимо от радиуса, работает над картинкой в 1/3–1/6 размера экрана — единицы миллисекунд.
/// Формат: Pbgra32, stride = width * 4.
/// </summary>
internal static class BoxBlur
{
    /// <summary>Радиус бокса для заданной сигмы: дисперсия трёх боксов радиуса r равна r² + r.</summary>
    public static int RadiusForSigma(double sigma)
        => Math.Max(0, (int)Math.Round((-1 + Math.Sqrt(1 + (4 * sigma * sigma))) / 2));

    public static void Apply(byte[] pixels, int width, int height, double sigma)
    {
        var r = RadiusForSigma(sigma);
        if (r <= 0 || width <= 1 || height <= 1) return;

        var tmp = new byte[pixels.Length];
        for (var pass = 0; pass < 3; pass++)
        {
            Horizontal(pixels, tmp, width, height, r);
            Vertical(tmp, pixels, width, height, r);
        }
    }

    private static void Horizontal(byte[] src, byte[] dst, int w, int h, int r)
    {
        var window = (2 * r) + 1;
        for (var y = 0; y < h; y++)
        {
            var row = y * w * 4;
            for (var ch = 0; ch < 4; ch++)
            {
                var sum = 0;
                // Края — повтор крайнего пикселя.
                for (var i = -r; i <= r; i++)
                {
                    sum += src[row + (Math.Clamp(i, 0, w - 1) * 4) + ch];
                }

                for (var x = 0; x < w; x++)
                {
                    dst[row + (x * 4) + ch] = (byte)((sum + (window / 2)) / window);
                    var add = Math.Min(x + r + 1, w - 1);
                    var sub = Math.Max(x - r, 0);
                    sum += src[row + (add * 4) + ch] - src[row + (sub * 4) + ch];
                }
            }
        }
    }

    private static void Vertical(byte[] src, byte[] dst, int w, int h, int r)
    {
        var window = (2 * r) + 1;
        var stride = w * 4;
        for (var x = 0; x < w; x++)
        {
            var col = x * 4;
            for (var ch = 0; ch < 4; ch++)
            {
                var sum = 0;
                for (var i = -r; i <= r; i++)
                {
                    sum += src[(Math.Clamp(i, 0, h - 1) * stride) + col + ch];
                }

                for (var y = 0; y < h; y++)
                {
                    dst[(y * stride) + col + ch] = (byte)((sum + (window / 2)) / window);
                    var add = Math.Min(y + r + 1, h - 1);
                    var sub = Math.Max(y - r, 0);
                    sum += src[(add * stride) + col + ch] - src[(sub * stride) + col + ch];
                }
            }
        }
    }
}
