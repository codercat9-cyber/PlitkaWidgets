namespace PlitkaWidgets.Core;

public enum DropAction
{
    Skip,
    Copy,
    Link,
}

public enum DropModifier
{
    None,
    ForceCopy,
    ForceLink,
}

/// <summary>Что сделать с одним брошенным на плитку элементом.</summary>
public readonly record struct DropStep(string Source, DropAction Action, string Destination);

/// <summary>
/// Решает, копировать или делать ярлык, по правилам Проводника:
/// папки и программы — ярлыком (копия exe без его DLL не запустится, папку незачем дублировать),
/// ярлыки и обычные файлы — копией. Ctrl — принудительно копия, Alt — принудительно ярлык.
/// Существующие файлы не перезаписываются: к имени добавляется « (2)», « (3)»…
/// </summary>
public static class DropPlanner
{
    private static readonly HashSet<string> ExecutableExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".msc", ".cpl", ".appref-ms",
    };

    public static DropAction Decide(string source, bool isDirectory, DropModifier modifier)
    {
        if (isDirectory)
        {
            // Копировать папку целиком в профиль плитки — это дублировать гигабайты. Только ярлык.
            return DropAction.Link;
        }

        var ext = Path.GetExtension(source);
        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            return DropAction.Copy;
        }

        return modifier switch
        {
            DropModifier.ForceCopy => DropAction.Copy,
            DropModifier.ForceLink => DropAction.Link,
            _ => ExecutableExt.Contains(ext) ? DropAction.Link : DropAction.Copy,
        };
    }

    public static IReadOnlyList<DropStep> Plan(IEnumerable<string> sources, string targetDir, DropModifier modifier, Func<string, bool> exists)
    {
        var steps = new List<DropStep>();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetDir));

        foreach (var raw in sources)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            var parent = Path.GetDirectoryName(source);

            // Элемент вытащили из этой же плитки и бросили обратно — ничего не делаем.
            if (parent is not null && string.Equals(Path.TrimEndingDirectorySeparator(parent), target, StringComparison.OrdinalIgnoreCase))
            {
                steps.Add(new DropStep(source, DropAction.Skip, source));
                continue;
            }

            var isDir = Directory.Exists(source);
            var action = Decide(source, isDir, modifier);
            var name = Path.GetFileName(source);
            if (string.IsNullOrEmpty(name))
            {
                // Корень диска: "D:\" → "Диск D"
                name = "Диск " + source.TrimEnd(':', '\\', '/');
            }

            string baseName;
            string ext;
            if (action == DropAction.Link)
            {
                baseName = isDir ? name : Path.GetFileNameWithoutExtension(name);
                ext = ".lnk";
            }
            else
            {
                baseName = Path.GetFileNameWithoutExtension(name);
                ext = Path.GetExtension(name);
            }

            var dest = Path.Combine(target, baseName + ext);
            for (var i = 2; exists(dest) || reserved.Contains(dest); i++)
            {
                dest = Path.Combine(target, $"{baseName} ({i}){ext}");
            }

            reserved.Add(dest);
            steps.Add(new DropStep(source, action, dest));
        }

        return steps;
    }
}
