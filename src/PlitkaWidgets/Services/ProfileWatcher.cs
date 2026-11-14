using System.Windows.Threading;
using PlitkaWidgets.Core;

namespace PlitkaWidgets.Services;

/// <summary>
/// Один FileSystemWatcher на всю папку Profiles (а не по одному на каждую плитку).
/// Плитка сама обновляется, если в её Files\ что-то положили через Проводник,
/// и подхватывает config.json, если его поменяли руками.
/// </summary>
internal sealed class ProfileWatcher : IDisposable
{
    private readonly FileSystemWatcher _fsw;
    private readonly Dispatcher _dispatcher;
    private readonly string _root;

    public ProfileWatcher(string root, Dispatcher dispatcher)
    {
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _dispatcher = dispatcher;
        Directory.CreateDirectory(_root);
        _fsw = new FileSystemWatcher(_root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
        };
        _fsw.Created += (_, e) => OnPath(e.FullPath);
        _fsw.Deleted += (_, e) => OnPath(e.FullPath);
        _fsw.Changed += (_, e) => OnPath(e.FullPath);
        _fsw.Renamed += (_, e) =>
        {
            OnPath(e.OldFullPath);
            OnPath(e.FullPath);
        };
        _fsw.Error += (_, e) =>
        {
            Log.Error("Переполнение буфера наблюдателя профилей, полное обновление", e.GetException());
            _dispatcher.BeginInvoke(() => Overflow?.Invoke());
        };
        _fsw.EnableRaisingEvents = true;
    }

    /// <summary>Изменилось содержимое Files\ профиля (id, полный путь изменённого элемента).</summary>
    public event Action<string, string>? FilesChanged;

    /// <summary>Изменился config.json профиля.</summary>
    public event Action<string>? ConfigChanged;

    /// <summary>Появилась или пропала папка профиля.</summary>
    public event Action? ProfilesChanged;

    /// <summary>События потеряны — всем пересканировать.</summary>
    public event Action? Overflow;

    public void Dispose() => _fsw.Dispose();

    private void OnPath(string fullPath)
    {
        var rel = Path.GetRelativePath(_root, fullPath);
        if (rel.StartsWith("..", StringComparison.Ordinal)) return;
        var parts = rel.Split(Path.DirectorySeparatorChar, 3);
        var id = parts[0];
        if (id.StartsWith('.')) return;

        if (parts.Length == 1)
        {
            _dispatcher.BeginInvoke(() => ProfilesChanged?.Invoke());
        }
        else if (parts[1].Equals("config.json", StringComparison.OrdinalIgnoreCase))
        {
            _dispatcher.BeginInvoke(() => ConfigChanged?.Invoke(id));
        }
        else if (parts[1].Equals("Files", StringComparison.OrdinalIgnoreCase))
        {
            _dispatcher.BeginInvoke(() => FilesChanged?.Invoke(id, fullPath));
        }
    }
}
