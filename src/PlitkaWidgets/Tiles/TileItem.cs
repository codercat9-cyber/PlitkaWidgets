using PlitkaWidgets.Core;

namespace PlitkaWidgets.Tiles;

/// <summary>Элемент внутри плитки: файл, ярлык или папка из Profiles\&lt;id&gt;\Files.</summary>
public sealed record TileItem(string Path, bool IsDirectory, string Title, string FileName)
{
    /// <summary>Сначала папки, потом файлы (как в Проводнике); внутри групп — по времени добавления.</summary>
    public static IEnumerable<TileItem> Scan(string filesDir)
    {
        var dirs = new List<(DateTime Created, TileItem Item)>();
        var files = new List<(DateTime Created, TileItem Item)>();
        try
        {
            var di = new DirectoryInfo(filesDir);
            foreach (var entry in di.EnumerateFileSystemInfos())
            {
                // desktop.ini, Thumbs.db и прочие скрытые/системные файлы не показываем.
                if ((entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                if (entry.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;

                if (entry is DirectoryInfo d)
                {
                    dirs.Add((d.CreationTimeUtc, new TileItem(d.FullName, true, d.Name, d.Name)));
                }
                else
                {
                    var title = System.IO.Path.GetFileNameWithoutExtension(entry.Name);
                    files.Add((entry.CreationTimeUtc, new TileItem(entry.FullName, false, title.Length == 0 ? entry.Name : title, entry.Name)));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Не читается папка плитки {filesDir}", ex);
        }

        return dirs.OrderBy(x => x.Created).Select(x => x.Item)
            .Concat(files.OrderBy(x => x.Created).Select(x => x.Item))
            .ToList();
    }
}
