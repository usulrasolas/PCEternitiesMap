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
        try { _user = UserPattern(userName, homeDirectory, options); }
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

    /// <summary>First words of the line put above text that could not be fully redacted.</summary>
    public const string IncompleteMark = "REDACTION INCOMPLETE";

    /// <summary>Longer names are cut to this for matching: nobody is called more, and a huge pattern can time out.</summary>
    internal const int MaxNameLength = 64;

    /// <summary>The redactor for the person running the app, built once.</summary>
    public static Redactor Machine { get; } = ForThisMachine();

    /// <summary>
    /// The text with the home folder, the user name and <paramref name="playerNames"/> replaced. Never throws. Each
    /// of the three is done on its own, so one that fails does not undo the others; the text then comes back with
    /// what could be done, under a first line starting <see cref="IncompleteMark"/> that names what could not.
    /// </summary>
    public string Redact(string? text, IReadOnlyList<string>? playerNames = null)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        var result = text;
        var failed = new List<string>();
        Step("home folder", t => _home is null ? t : _home.Replace(t, HomeMark));
        Step("user name", t => _user is null ? t : _user.Replace(t, UserMark));
        Step("player names", t => ReplacePlayers(t, playerNames));
        return failed.Count == 0
            ? result
            : $"{IncompleteMark}: could not take out the {string.Join(", ", failed)}. Read this part before sharing it.{Environment.NewLine}{result}";

        void Step(string what, Func<string, string> replace)
        {
            try { result = replace(result); }
            // No exception text: a regex timeout message holds the pattern, and the pattern holds the names.
            catch (Exception ex) { failed.Add($"{what} ({ex.GetType().Name})"); }
        }
    }

    /// <summary>True when <paramref name="redacted"/> carries the line saying something could not be taken out.</summary>
    public static bool IsIncomplete(string? redacted) => redacted?.StartsWith(IncompleteMark, StringComparison.Ordinal) == true;

    // Not inside a longer word, and not a link of a dotted name: a player called "System" or a user called "core"
    // must not turn System.IO.FileNotFoundException or EternitiesMap.Core.Game into nonsense in the stack trace.
    // A dotted name is told from a file name by what follows the dot: a capital (System.IO), not "annika.lock".
    private const string NotAfter = @"(?<!\w)(?<!\w\.)";
    private const string NotBefore = @"(?!\w)(?!\.(?-i:\p{Lu}))";

    private static string ReplacePlayers(string text, IReadOnlyList<string>? playerNames)
    {
        if (playerNames is null || playerNames.Count == 0) return text;
        // The number is the player's place in the list, so "Player 2" is the same person all through a report.
        var numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < playerNames.Count; i++)
        {
            var name = playerNames[i]?.Trim();
            // A single Latin letter or digit is in every other word; a single character of another script is a real name.
            if (string.IsNullOrEmpty(name) || (name.Length == 1 && name[0] < 128)) continue;
            if (name.Length > MaxNameLength) name = name[..MaxNameLength];
            numbers.TryAdd(name, i + 1);
        }
        if (numbers.Count == 0) return text;
        // One pass with the longest names first: "Annabel" is never read as "Ann" + "abel", and a replacement
        // ("Player 1") is never itself replaced when somebody is called "Player".
        var pattern = string.Join('|', numbers.Keys.OrderByDescending(n => n.Length).ThenBy(n => n, StringComparer.Ordinal)
            .Select(Regex.Escape));
        var names = new Regex($"{NotAfter}(?:{pattern}){NotBefore}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Timeout);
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
        var variants = new[] { trimmed, forward, back, back.Replace(@"\", @"\\"), string.Join('/', forward.Split('/').Select(s => Uri.EscapeDataString(s).Replace("%3A", ":"))) }
            .Distinct(StringComparer.Ordinal).OrderByDescending(v => v.Length).Select(Regex.Escape);
        // Not when the path goes on as a longer name: /home/ann must not match inside /home/annabel.
        return new Regex($@"(?:{string.Join('|', variants)})(?![\w-]|\.\w)", options, Timeout);
    }

    private static Regex? UserPattern(string? user, string? home, RegexOptions options)
    {
        // The user name, and the profile folder's own name when it differs (C:\Users\annik for the user Annika):
        // either can turn up in a path outside the home folder. Each also as a URL writes it (Annika%20Smith).
        var names = new List<string>();
        foreach (var candidate in new[] { user?.Trim(), LastSegment(home) })
        {
            if (candidate is null || candidate.Length < 3 || CommonNames.Contains(candidate)) continue;
            names.Add(candidate);
            var escaped = Uri.EscapeDataString(candidate);
            if (escaped != candidate) names.Add(escaped);
        }
        if (names.Count == 0) return null;
        var pattern = string.Join('|', names.Distinct(StringComparer.Ordinal).OrderByDescending(n => n.Length).Select(Regex.Escape));
        // A path segment or a whole word, never part of a longer word or of a dotted name.
        return new Regex($"{NotAfter}(?:{pattern}){NotBefore}", options, Timeout);
    }

    private static string? LastSegment(string? path)
    {
        var trimmed = path?.Trim().TrimEnd('/', '\\');
        if (string.IsNullOrEmpty(trimmed)) return null;
        var cut = trimmed.LastIndexOfAny(['/', '\\']);
        return cut < 0 ? null : trimmed[(cut + 1)..];
    }
}
