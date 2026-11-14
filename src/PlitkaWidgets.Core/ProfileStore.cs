using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using PlitkaWidgets.Core.Native;

namespace PlitkaWidgets.Core;

/// <summary>Профиль плитки: Profiles\&lt;Id&gt;\config.json + Profiles\&lt;Id&gt;\Files\.</summary>
public sealed record Profile(string Id, string Dir)
{
    public string FilesDir => Path.Combine(Dir, "Files");

    public string ConfigPath => Path.Combine(Dir, "config.json");
}

/// <summary>Работа с папкой Profiles: перечисление, создание, удаление в корзину, чтение/запись конфигов.</summary>
public sealed class ProfileStore
{
    // Кириллица пишется как есть, а не Иг... как в 1.x — конфиг можно читать глазами.
    private static readonly ConfigJsonContext Json = new(new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    });

    public ProfileStore(string rootDir)
    {
        RootDir = rootDir;
    }

    public string RootDir { get; }

    public IReadOnlyList<Profile> LoadAll()
    {
        Directory.CreateDirectory(RootDir);
        var list = new List<Profile>();
        foreach (var dir in Directory.EnumerateDirectories(RootDir))
        {
            var id = Path.GetFileName(dir);
            if (id.StartsWith('.')) continue;
            list.Add(new Profile(id, dir));
        }

        list.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    public Profile? Find(string id)
    {
        var dir = Path.Combine(RootDir, id);
        return Directory.Exists(dir) ? new Profile(id, dir) : null;
    }

    public Profile Create(string displayName)
    {
        var name = string.IsNullOrWhiteSpace(displayName) ? "Плитка" : displayName.Trim();
        var baseId = SanitizeId(name);
        var id = baseId;
        for (var i = 2; Directory.Exists(Path.Combine(RootDir, id)); i++)
        {
            id = $"{baseId} ({i})";
        }

        var profile = new Profile(id, Path.Combine(RootDir, id));
        Directory.CreateDirectory(profile.FilesDir);
        Save(profile, new TileConfig { Name = name });
        return profile;
    }

    public TileConfig Load(Profile profile)
    {
        try
        {
            if (!File.Exists(profile.ConfigPath))
            {
                return new TileConfig { Name = profile.Id }.Normalize();
            }

            var text = File.ReadAllText(profile.ConfigPath);
            var cfg = JsonSerializer.Deserialize(text, Json.TileConfig) ?? new TileConfig { Name = profile.Id };
            return cfg.Normalize();
        }
        catch (JsonException ex)
        {
            Log.Error($"Битый config.json в профиле {profile.Id}, беру настройки по умолчанию", ex);
            return new TileConfig { Name = profile.Id }.Normalize();
        }
        catch (IOException ex)
        {
            Log.Error($"Не читается config.json профиля {profile.Id}", ex);
            return new TileConfig { Name = profile.Id }.Normalize();
        }
    }

    /// <summary>Атомарная запись: сначала во временный файл, потом замена. Конфиг не бьётся при сбое питания.</summary>
    public void Save(Profile profile, TileConfig config)
    {
        Directory.CreateDirectory(profile.Dir);
        var tmp = profile.ConfigPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, Json.TileConfig));
        File.Move(tmp, profile.ConfigPath, overwrite: true);
    }

    /// <summary>Удаляет профиль целиком в корзину Windows (можно восстановить).</summary>
    public bool DeleteToRecycleBin(Profile profile) => RecycleBin.Send(profile.Dir);

    public static string SanitizeId(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray();
        var id = new string(chars).Trim(' ', '.');
        if (id.Length == 0) id = "Плитка";
        if (id.Length > 60) id = id[..60].TrimEnd(' ', '.');
        return id;
    }
}
