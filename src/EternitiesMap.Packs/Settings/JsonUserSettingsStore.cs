using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using EternitiesMap.Core;

namespace EternitiesMap.Packs.Settings;

/// <summary>
/// settings.json: camelCase, indented, enums as strings. Reads leniently (comments, trailing commas, bad fields reset);
/// a file that still can't be read is copied to "&lt;name&gt;.bad" before defaults are used. Saves atomically (temp file then move).
/// When that backup fails, the next save retries it and refuses to overwrite the original until the backup succeeds.
/// </summary>
public sealed class JsonUserSettingsStore : IUserSettingsStore
{
    private const string ResetWarning = "Your settings file couldn't be read and was reset to defaults";
    private const string FieldWarning = "Some settings were reset to defaults";

    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly Func<string, string> _readAllText;
    private readonly Action<string, string, bool> _copyFile;
    private readonly Action<string, string> _writeAllText;
    private bool _protectExisting;

    public JsonUserSettingsStore(string path) : this(path, File.ReadAllText, File.Copy, File.WriteAllText) { }

    /// <summary>Test seam: replaces file IO so read and backup failures can be simulated deterministically.</summary>
    internal JsonUserSettingsStore(string path, Func<string, string> readAllText, Action<string, string, bool> copyFile,
        Action<string, string>? writeAllText = null)
    {
        _path = path;
        _readAllText = readAllText;
        _copyFile = copyFile;
        _writeAllText = writeAllText ?? File.WriteAllText;
    }

    public (UserSettings Settings, string? Warning) Load()
    {
        _protectExisting = false;
        string text;
        try
        {
            if (!File.Exists(_path)) return (new UserSettings(), null);
            text = _readAllText(_path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Unreadable();
        }

        try
        {
            using var doc = JsonDocument.Parse(text, ReadOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return Unreadable();
            var bad = false;
            var root = doc.RootElement;
            var settings = new UserSettings
            {
                Game = ReadGame(root, ref bad),
                UseScryfallImages = ReadBool(root, "useScryfallImages", false, ref bad),
                PackEnabled = ReadBoolMap(root, "packEnabled", AsBool, ref bad),
                Options = ReadBoolMap(root, "options", AsBool, ref bad),
                PackSettings = ReadTextMap(root, "packSettings", AsText, ref bad),
            };
            return (settings, bad ? FieldWarning : null);
        }
        catch (JsonException)
        {
            return Unreadable();
        }
    }

    /// <summary>Defaults; the unreadable file is kept as "&lt;name&gt;.bad" (replacing an older one) when it can be copied.</summary>
    private (UserSettings, string) Unreadable()
    {
        var badPath = _path + ".bad";
        try
        {
            _copyFile(_path, badPath, true);
            _protectExisting = false;
            return (new UserSettings(), $"{ResetWarning} (your old file was saved as {Path.GetFileName(badPath)})");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _protectExisting = true;
            return (new UserSettings(), ResetWarning);
        }
    }

    /// <summary>
    /// Re-checks a pending backup when the protected original still exists; if it has gone, there is nothing left
    /// to protect and saving can continue.
    /// </summary>
    public void Save(UserSettings s)
    {
        if (_protectExisting)
        {
            if (File.Exists(_path))
            {
                try
                {
                    _copyFile(_path, _path + ".bad", true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new IOException("Your settings file couldn't be backed up, so it wasn't overwritten", e);
                }
            }
            _protectExisting = false;
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var clamped = s with
        {
            Game = s.Game with
            {
                PhenomenonWalkChance = Math.Clamp(s.Game.PhenomenonWalkChance, 0, 100),
                PhenomenonHellrideChance = Math.Clamp(s.Game.PhenomenonHellrideChance, 0, 100),
            },
        };
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            _writeAllText(temp, JsonSerializer.Serialize(clamped, WriteOptions));
            File.Move(temp, _path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static GameSettings ReadGame(JsonElement root, ref bool bad)
    {
        var d = new GameSettings();
        if (!root.TryGetProperty("game", out var g)) return d;
        if (g.ValueKind != JsonValueKind.Object)
        {
            bad = true;
            return d;
        }
        return d with
        {
            CullDistantPlanes = ReadBool(g, "cullDistantPlanes", d.CullDistantPlanes, ref bad),
            DistanceReset = ReadBool(g, "distanceReset", d.DistanceReset, ref bad),
            PreTranslateReset = ReadBool(g, "preTranslateReset", d.PreTranslateReset, ref bad),
            ResetOnReturn = ReadBool(g, "resetOnReturn", d.ResetOnReturn, ref bad),
            PhenomenonMode = ReadMode(g, d.PhenomenonMode, ref bad),
            PhenomenonWalkChance = ReadPercent(g, "phenomenonWalkChance", d.PhenomenonWalkChance, ref bad),
            PhenomenonHellrideChance = ReadPercent(g, "phenomenonHellrideChance", d.PhenomenonHellrideChance, ref bad),
        };
    }

    private static bool ReadBool(JsonElement parent, string name, bool fallback, ref bool bad)
    {
        if (!parent.TryGetProperty(name, out var e)) return fallback;
        if (e.ValueKind is JsonValueKind.True or JsonValueKind.False) return e.GetBoolean();
        bad = true;
        return fallback;
    }

    private static int ReadPercent(JsonElement parent, string name, int fallback, ref bool bad)
    {
        if (!parent.TryGetProperty(name, out var e)) return fallback;
        if (e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var v))
            return (int)Math.Clamp(Math.Round(v), 0, 100);
        bad = true;
        return fallback;
    }

    private static PhenomenonMode ReadMode(JsonElement parent, PhenomenonMode fallback, ref bool bad)
    {
        if (!parent.TryGetProperty("phenomenonMode", out var e)) return fallback;
        if (e.ValueKind == JsonValueKind.String && Enum.TryParse<PhenomenonMode>(e.GetString(), true, out var m)
            && Enum.IsDefined(m))
            return m;
        bad = true;
        return fallback;
    }

    private static bool? AsBool(JsonElement e) =>
        e.ValueKind is JsonValueKind.True or JsonValueKind.False ? e.GetBoolean() : null;

    private static string? AsText(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null,
    };

    private static Dictionary<string, bool> ReadBoolMap(JsonElement parent, string name, Func<JsonElement, bool?> convert, ref bool bad)
    {
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (!parent.TryGetProperty(name, out var e)) return result;
        if (e.ValueKind != JsonValueKind.Object)
        {
            bad = true;
            return result;
        }
        foreach (var p in e.EnumerateObject())
        {
            var v = convert(p.Value);
            if (v is null) bad = true;
            else result[p.Name] = v.Value;
        }
        return result;
    }

    private static Dictionary<string, string> ReadTextMap(JsonElement parent, string name, Func<JsonElement, string?> convert, ref bool bad)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!parent.TryGetProperty(name, out var e)) return result;
        if (e.ValueKind != JsonValueKind.Object)
        {
            bad = true;
            return result;
        }
        foreach (var p in e.EnumerateObject())
        {
            var v = convert(p.Value);
            if (v is null) bad = true;
            else result[p.Name] = v;
        }
        return result;
    }
}
