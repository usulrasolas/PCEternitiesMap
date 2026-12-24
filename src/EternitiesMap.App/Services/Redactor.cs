using System.Globalization;
using System.Text.RegularExpressions;

namespace EternitiesMap.App.Services;

/// <summary>
/// Takes what identifies the person out of text bound for a crash report or the app log: the home folder becomes ~,
/// the OS user name &lt;user&gt;, and each player name "Player 1", "Player 2", … in the order given.
/// It cannot know about anything else (a card-set folder named after someone, say), which the report tells its reader.
/// </summary>
public sealed class Redactor
{
    public const string HomeMark = "~";
    public const string UserMark = "<user>";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    // User names that are also plain words in paths and messages: replacing them would mangle the text and hide nothing.
    private static readonly HashSet<string> CommonNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "user", "users", "admin", "administrator", "root", "home", "guest", "owner", "default", "public", "system",
        "runner", "test", "player", "app", "local", "share", "temp", "tmp",
    };

    private readonly Regex? _home;
    private readonly Regex? _user;

    /// <summary>Nothing is known about the machine: only player names are replaced.</summary>
    public static Redactor None { get; } = new(null, null, false);

    /// <param name="homeDirectory">The home/profile folder; null or empty: not replaced.</param>
    /// <param name="userName">The OS user name; null, shorter than 3 characters or a common word: not replaced.</param>
    /// <param name="ignoreCase">True where the file system ignores case (Windows).</param>
    public Redactor(string? homeDirectory, string? userName, bool ignoreCase)
    {
        var options = RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
        try { _home = HomePattern(homeDirectory, options); }
        catch (Exception) { _home = null; }
        try { _user = UserPattern(userName, options); }
        catch (Exception) { _user = null; }
    }

    /// <summary>The redactor for the person running the app. Never throws: what can't be read is not replaced.</summary>
    public static Redactor ForThisMachine()
    {
        string? home = null, user = null;
        try { home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify); }
        catch (Exception) { }
        try { user = Environment.UserName; }
        catch (Exception) { }
        return new Redactor(home, user, OperatingSystem.IsWindows());
    }

    /// <summary>
    /// The text with the home folder, the user name and <paramref name="playerNames"/> replaced. Never throws: when
    /// something goes wrong the text comes back as it was (a report is worth more than nothing) under a first line
    /// "Redaction failed: reason".
    /// </summary>
    public string Redact(string? text, IReadOnlyList<string>? playerNames = null)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        try
        {
            var result = text;
            if (_home is not null) result = _home.Replace(result, HomeMark);
            if (_user is not null) result = _user.Replace(result, UserMark);
            return ReplacePlayers(result, playerNames);
        }
        catch (Exception ex)
        {
            return $"Redaction failed: {ex.GetType().Name}{Environment.NewLine}{text}";
        }
    }

    private static string ReplacePlayers(string text, IReadOnlyList<string>? playerNames)
    {
        if (playerNames is null || playerNames.Count == 0) return text;
        // The number is the player's place in the list, so "Player 2" is the same person all through a report.
        var numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < playerNames.Count; i++)
        {
            var name = playerNames[i]?.Trim();
            if (name is null || name.Length < 2) continue;
            numbers.TryAdd(name, i + 1);
        }
        if (numbers.Count == 0) return text;
        // One pass with the longest names first: "Annabel" is never read as "Ann" + "abel", and a replacement
        // ("Player 1") is never itself replaced when somebody is called "Player".
        var pattern = string.Join('|', numbers.Keys.OrderByDescending(n => n.Length).ThenBy(n => n, StringComparer.Ordinal)
            .Select(Regex.Escape));
        var names = new Regex($@"(?<!\w)(?:{pattern})(?!\w)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Timeout);
        return names.Replace(text, match => numbers.TryGetValue(match.Value, out var number)
            ? "Player " + number.ToString(CultureInfo.InvariantCulture)
            : match.Value);
    }

    private static Regex? HomePattern(string? home, RegexOptions options)
    {
        if (string.IsNullOrWhiteSpace(home)) return null;
        var trimmed = home.Trim().TrimEnd('/', '\\');
        // "/" or "C:" is no home folder worth the name: replacing it would turn every path into ~.
        if (trimmed.Length < 4) return null;
        var forward = trimmed.Replace('\\', '/');
        var back = trimmed.Replace('/', '\\');
        // The same path as other writers spell it: either separator, and backslashes doubled as JSON writes them.
        var variants = new[] { trimmed, forward, back, back.Replace(@"\", @"\\") }
            .Distinct(StringComparer.Ordinal).OrderByDescending(v => v.Length).Select(Regex.Escape);
        // Not when the path goes on as a longer name: /home/ann must not match inside /home/annabel.
        return new Regex($@"(?:{string.Join('|', variants)})(?![\w-]|\.\w)", options, Timeout);
    }

    private static Regex? UserPattern(string? user, RegexOptions options)
    {
        var name = user?.Trim();
        if (name is null || name.Length < 3 || CommonNames.Contains(name)) return null;
        // A path segment or a whole word, never part of a longer word.
        return new Regex($@"(?<!\w){Regex.Escape(name)}(?!\w)", options, Timeout);
    }
}
