using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using EternitiesMap.Core;

namespace EternitiesMap.Packs.Settings;

/// <summary>
/// settings.json: camelCase, indented, enums as strings. Reads leniently (comments, trailing commas, bad fields reset);
/// files larger than <see cref="MaxSettingsBytes"/> and files that still can't be read are never parsed: defaults are
/// used and the reset path applies (the unreadable/oversized file is copied to "&lt;name&gt;.bad" when possible before
/// defaults are used). Saves atomically (temp file then move). When that backup fails, the next save retries it and
/// refuses to overwrite the original until the backup succeeds.
/// </summary>
public sealed class JsonUserSettingsStore : IUserSettingsStore
{
    internal const int MaxSettingsBytes = 1024 * 1024;
    /// <summary>The last load's warning, built in any language: it is shown translated and logged in English.</summary>
    private Func<CultureInfo, string>? _warning;

    public string? WarningIn(CultureInfo language) => _warning?.Invoke(language);

    private static string Text(string key, CultureInfo language) => PackStrings.ResourceManager.GetString(key, language)!;

    private string Warn(Func<CultureInfo, string> warning)
    {
        _warning = warning;
        return warning(CultureInfo.CurrentUICulture);
    }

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

    public JsonUserSettingsStore(string path) : this(path, ReadAllTextBounded, File.Copy, File.WriteAllText) { }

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
        _warning = null;
        string text;
        try
        {
            if (Directory.Exists(_path))
                return (new UserSettings(), Warn(c => string.Format(Text(nameof(PackStrings.Settings_IsFolder), c), Path.GetFileName(_path))));
            if (!File.Exists(_path)) return (new UserSettings(), null);
            if (new FileInfo(_path).Length > MaxSettingsBytes) return Unreadable();
            text = _readAllText(_path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Unreadable();
        }
        if (text.Length > MaxSettingsBytes) return Unreadable();

        try
        {
            using var doc = JsonDocument.Parse(text, ReadOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return Unreadable();
            var bad = false;
            var root = doc.RootElement;
            var settings = new UserSettings
            {
                Game = ReadGame(root, ref bad),
                Language = ReadString(root, "language", ref bad),
                UseScryfallImages = ReadBool(root, "useScryfallImages", false, ref bad),
                MovingStars = ReadBool(root, "movingStars", true, ref bad),
                TwinklingStars = ReadBool(root, "twinklingStars", false, ref bad),
                PackEnabled = ReadBoolMap(root, "packEnabled", AsBool, ref bad),
                Options = ReadBoolMap(root, "options", AsBool, ref bad),
                PackSettings = ReadTextMap(root, "packSettings", AsText, ref bad),
            };
            return (settings, bad ? Warn(c => Text(nameof(PackStrings.Settings_FieldsReset), c)) : null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: reading an unpaired surrogate escape (e.g. "\ud800") as a string.
            return Unreadable();
        }
    }

    /// <summary>Reads at most <see cref="MaxSettingsBytes"/> + 1 chars, so an oversized file is never fully buffered or parsed.</summary>
    private static string ReadAllTextBounded(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new StreamReader(stream);
        var buffer = new char[MaxSettingsBytes + 1];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = reader.Read(buffer, read, buffer.Length - read);
            if (n == 0) break;
            read += n;
        }
        return new string(buffer, 0, read);
    }

    /// <summary>Defaults; the unreadable file is kept as "&lt;name&gt;.bad" (replacing an older one) when it can be copied.</summary>
    private (UserSettings, string) Unreadable()
    {
        var badPath = _path + ".bad";
        try
        {
            _copyFile(_path, badPath, true);
            _protectExisting = false;
            return (new UserSettings(), Warn(c => string.Format(Text(nameof(PackStrings.Settings_ResetWithBackup), c),
                Text(nameof(PackStrings.Settings_Reset), c), Path.GetFileName(badPath))));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _protectExisting = true;
            return (new UserSettings(), Warn(c => Text(nameof(PackStrings.Settings_Reset), c)));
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
                    throw new IOException(PackStrings.Settings_NotBackedUp, e);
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

    /// <summary>The text value of <paramref name="name"/>; "" when absent, or (marked bad) when it isn't text.</summary>
    private static string ReadString(JsonElement parent, string name, ref bool bad)
    {
        if (!parent.TryGetProperty(name, out var e)) return "";
        if (e.ValueKind == JsonValueKind.String) return e.GetString() ?? "";
        bad = true;
        return "";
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
        // Names only: Enum.TryParse would also accept a numeric string such as "1".
        if (e.ValueKind == JsonValueKind.String && e.GetString() is { } text
            && !text.Any(c => char.IsAsciiDigit(c) || c is '-' or '+' or ',')
            && Enum.TryParse<PhenomenonMode>(text, true, out var m) && Enum.IsDefined(m))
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
