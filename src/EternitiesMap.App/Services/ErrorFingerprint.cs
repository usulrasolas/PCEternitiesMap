using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace EternitiesMap.App.Services;

/// <summary>
/// A short code for "the same bug": the type of the exception at the root and the methods it was thrown through.
/// File paths, line numbers and parameter lists are left out, so one bug gives one code on every machine and build,
/// and two reports can be matched by reading eight characters.
/// </summary>
public static class ErrorFingerprint
{
    public const int Frames = 5;
    private const int MaxUnwrap = 16;

    // "   at Namespace.Type.Method(String arg) in /path/File.cs:line 12": the method is the token before the first
    // bracket. The word in front ("at") is not matched by name, so a translated runtime reads the same way.
    private static readonly Regex Frame = new(@"^\s*\S+\s+(?<method>[^\s(]+)\(",
        RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1));

    // The compiler numbers lambdas, local functions and async state machines (<Run>b__12_0, <Load>d__7): the numbers
    // move when unrelated code is added to the class, so they are no part of the code.
    private static readonly Regex Ordinal = new(@"(?<=__)\d+(_\d+)*|(?<=[|`])\d+(_\d+)*",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Eight lower-case hex characters. Never throws: anything unreadable counts as missing.</summary>
    public static string Of(Exception? exception)
    {
        try { return Hash(Signature(exception)); }
        catch (Exception) { return Hash("unknown"); }
    }

    /// <summary>What is hashed: the root cause's type, then one line per frame ("Namespace.Type.Method"), top first.</summary>
    internal static string Signature(Exception? exception)
    {
        if (exception is null) return "null";
        var root = RootCause(exception);
        string type;
        try { type = root.GetType().FullName ?? root.GetType().Name; }
        catch (Exception) { type = "unknown"; }
        string? trace;
        // StackTrace is virtual: an exception type can make it throw.
        try { trace = root.StackTrace; }
        catch (Exception) { trace = null; }
        return Signature(type, trace);
    }

    /// <summary>The signature for a type name and a stack trace as text; null or empty when it was never thrown.</summary>
    internal static string Signature(string typeName, string? stackTrace)
    {
        var lines = new List<string> { typeName };
        if (!string.IsNullOrEmpty(stackTrace))
        {
            try
            {
                foreach (Match match in Frame.Matches(stackTrace))
                {
                    lines.Add(Ordinal.Replace(match.Groups["method"].Value, ""));
                    if (lines.Count > Frames) break;
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // Keep the frames read so far: a shorter signature is still a stable one.
            }
        }
        return string.Join('\n', lines);
    }

    /// <summary>Wrappers that only say "something inside failed" are skipped, down to the exception that says what.</summary>
    internal static Exception RootCause(Exception exception)
    {
        var current = exception;
        for (var depth = 0; depth < MaxUnwrap; depth++)
        {
            Exception? inner;
            try
            {
                inner = current switch
                {
                    // Of several, the first: an aggregate that was never thrown has no stack of its own, and every
                    // such aggregate would otherwise share one code.
                    AggregateException { InnerExceptions.Count: > 0 } aggregate => aggregate.InnerExceptions[0],
                    TargetInvocationException or TypeInitializationException => current.InnerException,
                    // The engine's wrapper for "this card's behaviour threw": always thrown from the same guard, so
                    // on its own every failing card would get one code. By name: the type lives in Core and this
                    // file must not need it to compile.
                    _ when current.GetType().Name == "BehaviourFailedException" => current.InnerException,
                    _ => null,
                };
            }
            catch (Exception) { inner = null; }
            if (inner is null) break;
            current = inner;
        }
        return current;
    }

    private static string Hash(string signature) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature)), 0, 4).ToLowerInvariant();
}
