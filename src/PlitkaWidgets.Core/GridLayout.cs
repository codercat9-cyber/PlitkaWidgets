namespace PlitkaWidgets.Core;

/// <summary>Прямоугольник рабочей области монитора в DIP.</summary>
public readonly record struct WorkArea(double Left, double Top, double Width, double Height);

/// <summary>Ячейка сетки. Ключ включает монитор, чтобы плитки на разных экранах не делили ячейки.</summary>
public readonly record struct GridCell(int Col, int Row);

/// <summary>
/// Сетка рабочего стола для свёрнутых плиток: отступ от края + равномерно растянутые промежутки,
/// как у значков рабочего стола. Чистая математика, без WPF — покрыта тестами.
/// </summary>
public sealed class GridLayout
{
    public const double TileSize = 64;

    public GridLayout(WorkArea area, double margin, double gap)
    {
        Area = area;
        Margin = Math.Max(0, margin);
        var g = Math.Max(0, gap);

        Cols = Math.Max(2, (int)Math.Round((area.Width - (2 * Margin) + g) / (TileSize + g)));
        Rows = Math.Max(2, (int)Math.Round((area.Height - (2 * Margin) + g) / (TileSize + g)));

        // Промежутки растягиваются так, чтобы крайние плитки стояли ровно на отступе от края.
        StepX = TileSize + Math.Max(0, (area.Width - (2 * Margin) - (Cols * TileSize)) / (Cols - 1));
        StepY = TileSize + Math.Max(0, (area.Height - (2 * Margin) - (Rows * TileSize)) / (Rows - 1));
    }

    public WorkArea Area { get; }

    public double Margin { get; }

    public int Cols { get; }

    public int Rows { get; }

    public double StepX { get; }

    public double StepY { get; }

    public GridCell CellAt(double left, double top)
    {
        var col = (int)Math.Round((left - Area.Left - Margin) / StepX);
        var row = (int)Math.Round((top - Area.Top - Margin) / StepY);
        return new GridCell(Math.Clamp(col, 0, Cols - 1), Math.Clamp(row, 0, Rows - 1));
    }

    public (double Left, double Top) PositionOf(GridCell cell)
        => (Area.Left + Margin + (cell.Col * StepX), Area.Top + Margin + (cell.Row * StepY));

    /// <summary>Ближайшая к <paramref name="wanted"/> свободная ячейка (по расстоянию на экране).</summary>
    public GridCell? NearestFree(GridCell wanted, Func<GridCell, bool> isTaken)
    {
        if (!isTaken(wanted)) return wanted;

        GridCell? best = null;
        var bestDist = double.MaxValue;
        for (var r = 0; r < Rows; r++)
        {
            for (var c = 0; c < Cols; c++)
            {
                var cell = new GridCell(c, r);
                if (isTaken(cell)) continue;
                var dx = (c - wanted.Col) * StepX;
                var dy = (r - wanted.Row) * StepY;
                var d = (dx * dx) + (dy * dy);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = cell;
                }
            }
        }

        return best;
    }

    /// <summary>Ключ занятости ячейки, уникальный в пределах всех мониторов.</summary>
    public string KeyOf(GridCell cell)
        => FormattableString.Invariant($"{Area.Left:0},{Area.Top:0}:{cell.Col},{cell.Row}");
}
