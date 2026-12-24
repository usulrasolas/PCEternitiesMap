using System.Reflection;
using System.Runtime.CompilerServices;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Services;

public sealed class ErrorFingerprintTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Exception ThrownHere(Func<Exception> make)
    {
        try { throw make(); }
        catch (Exception ex) { return ex; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Exception ThrownElsewhere(Func<Exception> make)
    {
        try { throw make(); }
        catch (Exception ex) { return ex; }
    }

    private sealed class TraceThrows : Exception
    {
        public override string StackTrace => throw new InvalidOperationException("no trace for you");
    }

    private sealed class EverythingThrows : Exception
    {
        public override string StackTrace => throw new InvalidOperationException("trace");
        public override string Message => throw new InvalidOperationException("message");
        public override string ToString() => throw new InvalidOperationException("text");
    }

    [Fact]
    public void Of_IsEightLowerCaseHexCharacters()
    {
        var code = ErrorFingerprint.Of(ThrownHere(() => new InvalidOperationException("boom")));
        Assert.Matches("^[0-9a-f]{8}$", code);
    }

    [Fact]
    public void Of_SameTypeThrownFromTheSamePlaceTwice_IsTheSame_WhateverTheMessage()
    {
        var first = ErrorFingerprint.Of(ThrownHere(() => new InvalidOperationException("one")));
        var second = ErrorFingerprint.Of(ThrownHere(() => new InvalidOperationException("two, with /home/ann/file.txt in it")));
        Assert.Equal(first, second);
    }

    [Fact]
    public void Of_AnotherPlaceOrAnotherType_IsDifferent()
    {
        var here = ErrorFingerprint.Of(ThrownHere(() => new InvalidOperationException("x")));
        Assert.NotEqual(here, ErrorFingerprint.Of(ThrownElsewhere(() => new InvalidOperationException("x"))));
        Assert.NotEqual(here, ErrorFingerprint.Of(ThrownHere(() => new FormatException("x"))));
    }

    [Fact]
    public void Signature_NamesTheTypeAndTheMethods_WithoutParametersFilesOrLines()
    {
        var signature = ErrorFingerprint.Signature(ThrownHere(() => new InvalidOperationException("boom")));
        var lines = signature.Split('\n');
        Assert.Equal("System.InvalidOperationException", lines[0]);
        Assert.Equal($"{typeof(ErrorFingerprintTests).FullName}.{nameof(ThrownHere)}", lines[1]);
        Assert.InRange(lines.Length, 2, ErrorFingerprint.Frames + 1);
        Assert.DoesNotContain("(", signature);
        Assert.DoesNotContain(".cs", signature);
        Assert.DoesNotContain("boom", signature);
    }

    [Fact]
    public void Signature_WithAndWithoutSymbols_OnAnyMachine_IsTheSame()
    {
        const string withSymbols = """
               at EternitiesMap.Core.Game.Roll(Int32 sides) in /home/ann/src/EternitiesMap.Core/Game.cs:line 120
               at EternitiesMap.App.ViewModels.BoardViewModel.Run(Func`1 action) in /home/ann/src/App/BoardViewModel.cs:line 240
            """;
        const string otherMachine = """
               at EternitiesMap.Core.Game.Roll(Int32 sides) in C:\Users\Bob\src\EternitiesMap.Core\Game.cs:line 131
               at EternitiesMap.App.ViewModels.BoardViewModel.Run(Func`1 action) in C:\Users\Bob\src\App\BoardViewModel.cs:line 244
            """;
        const string withoutSymbols = """
               at EternitiesMap.Core.Game.Roll(Int32 sides)
               at EternitiesMap.App.ViewModels.BoardViewModel.Run(Func`1 action)
            """;
        var expected = "System.InvalidOperationException\nEternitiesMap.Core.Game.Roll\nEternitiesMap.App.ViewModels.BoardViewModel.Run";
        Assert.Equal(expected, ErrorFingerprint.Signature("System.InvalidOperationException", withSymbols));
        Assert.Equal(expected, ErrorFingerprint.Signature("System.InvalidOperationException", otherMachine));
        Assert.Equal(expected, ErrorFingerprint.Signature("System.InvalidOperationException", withoutSymbols));
    }

    [Fact]
    public void Signature_TakesTheTopFiveFrames_AndSkipsLinesThatAreNotFrames()
    {
        var trace = string.Join('\n', Enumerable.Range(1, 4).Select(i => $"   at N.T.M{i}(Int32 x) in /src/T.cs:line {i}")
            .Append("--- End of stack trace from previous location ---")
            .Concat(Enumerable.Range(5, 4).Select(i => $"   at N.T.M{i}()")));
        Assert.Equal("E\nN.T.M1\nN.T.M2\nN.T.M3\nN.T.M4\nN.T.M5", ErrorFingerprint.Signature("E", trace));
    }

    [Fact]
    public void Signature_CompilerOrdinals_AreLeftOut_SoUnrelatedEditsKeepTheCode()
    {
        var before = ErrorFingerprint.Signature("E", "   at N.T.<>c.<Run>b__12_0(Object x)\n   at N.T.<Load>d__7.MoveNext()\n   at N.T.<Run>g__Local|3_1()");
        var after = ErrorFingerprint.Signature("E", "   at N.T.<>c.<Run>b__14_2(Object x)\n   at N.T.<Load>d__9.MoveNext()\n   at N.T.<Run>g__Local|5_0()");
        Assert.Equal(before, after);
        Assert.Contains("<Run>b__", before);
    }

    [Fact]
    public void Of_Wrappers_AreUnwrappedToTheCause()
    {
        var cause = ThrownHere(() => new FormatException("cause"));
        var expected = ErrorFingerprint.Of(cause);
        Assert.Equal(expected, ErrorFingerprint.Of(new AggregateException(cause)));
        Assert.Equal(expected, ErrorFingerprint.Of(new TargetInvocationException(cause)));
        Assert.Equal(expected, ErrorFingerprint.Of(new TypeInitializationException("Some.Type", cause)));
        Assert.Equal(expected, ErrorFingerprint.Of(new AggregateException(new TargetInvocationException(cause))));
    }

    [Fact]
    public void Of_AggregatesOfSeveral_UseTheFirst_AndOtherWrappersAreNotUnwrapped()
    {
        var cause = ThrownHere(() => new FormatException("cause"));
        Assert.Same(cause, ErrorFingerprint.RootCause(new AggregateException(cause)));
        // An aggregate that was never thrown has no stack: by its type alone every one of them would share a code.
        var several = new AggregateException(cause, new FormatException("another"));
        Assert.Same(cause, ErrorFingerprint.RootCause(several));
        Assert.NotEqual(ErrorFingerprint.Of(several),
            ErrorFingerprint.Of(new AggregateException(ThrownHere(() => new InvalidOperationException("x")), cause)));
        var plain = new InvalidOperationException("outer", cause);
        Assert.Same(plain, ErrorFingerprint.RootCause(plain));
    }

    /// <summary>Stands in for the engine's wrapper of the same name (it lives in Core): matched by name.</summary>
    private sealed class BehaviourFailedException(Exception inner) : Exception("card failed", inner);

    [Fact]
    public void Of_TheEnginesCardFailureWrapper_IsUnwrapped_SoDifferentBugsInCardsGetDifferentCodes()
    {
        static Exception Wrapped(Exception cause)
        {
            try { throw new BehaviourFailedException(cause); } // always thrown from the same place, like the engine's guard
            catch (Exception ex) { return ex; }
        }
        var one = ThrownHere(() => new FormatException("one"));
        var other = ThrownHere(() => new InvalidOperationException("other"));
        Assert.Same(one, ErrorFingerprint.RootCause(Wrapped(one)));
        Assert.NotEqual(ErrorFingerprint.Of(Wrapped(one)), ErrorFingerprint.Of(Wrapped(other)));
        Assert.Equal(ErrorFingerprint.Of(one), ErrorFingerprint.Of(Wrapped(one)));
    }

    private sealed class FailsOnChaos(Func<Exception> make) : EternitiesMap.Core.Behaviours.IBehaviour
    {
        public void OnChaos(EternitiesMap.Core.Behaviours.IBehaviourContext ctx, EternitiesMap.Core.Cards.CardDef self) => throw make();
    }

    /// <summary>The real thing: what the engine throws when a card's chaos ability fails.</summary>
    private static EternitiesMap.Core.Behaviours.BehaviourFailedException EngineFailure(Func<Exception> make)
    {
        var registry = EternitiesMap.Core.Behaviours.BehaviourRegistry.CreateDefault();
        registry.Register("fails", _ => new FailsOnChaos(make));
        var game = new EternitiesMap.Core.Game(
            [TestSupport.TestCards.Plane("P0", null, TestSupport.TestCards.B("fails")), .. TestSupport.TestCards.Planes(12, from: 1)],
            new EternitiesMap.Core.GameSettings { PhenomenonMode = EternitiesMap.Core.PhenomenonMode.Off },
            new TestSupport.StableRandom(), registry, new TestSupport.NoPackSettings());
        Assert.True(game.Start().Ok);
        return Assert.Throws<EternitiesMap.Core.Behaviours.BehaviourFailedException>(() => game.RollChaos());
    }

    [Fact]
    public void Of_ARealCardFailureFromTheEngine_IsCodedByWhatTheCardThrew_NotByTheEnginesGuard()
    {
        var format = EngineFailure(() => new FormatException("one bug"));
        var invalid = EngineFailure(() => new InvalidOperationException("another bug"));

        Assert.IsType<FormatException>(ErrorFingerprint.RootCause(format));
        Assert.NotEqual(ErrorFingerprint.Of(format), ErrorFingerprint.Of(invalid));
        // The same bug twice gives the same code.
        Assert.Equal(ErrorFingerprint.Of(format), ErrorFingerprint.Of(EngineFailure(() => new FormatException("one bug"))));
    }

    [Fact]
    public void Of_NeverThrown_UsesTheTypeAlone()
    {
        Assert.Equal("System.FormatException", ErrorFingerprint.Signature(new FormatException("never thrown")));
        Assert.Equal(ErrorFingerprint.Of(new FormatException("a")), ErrorFingerprint.Of(new FormatException("b")));
        Assert.NotEqual(ErrorFingerprint.Of(new FormatException("a")), ErrorFingerprint.Of(new ArgumentException("a")));
    }

    [Fact]
    public void Of_NeverThrows_WhateverItIsGiven()
    {
        Assert.Matches("^[0-9a-f]{8}$", ErrorFingerprint.Of(null));
        Assert.Matches("^[0-9a-f]{8}$", ErrorFingerprint.Of(new TraceThrows()));
        Assert.Matches("^[0-9a-f]{8}$", ErrorFingerprint.Of(new EverythingThrows()));
        Assert.Matches("^[0-9a-f]{8}$", ErrorFingerprint.Of(new AggregateException()));
        Assert.Matches("^[0-9a-f]{8}$", ErrorFingerprint.Of(new TargetInvocationException(null)));
        Assert.Equal(typeof(TraceThrows).FullName, ErrorFingerprint.Signature(new TraceThrows()));
        Assert.Equal("E", ErrorFingerprint.Signature("E", "garbage ((( \n\n at \n at ( "));
        // A chain of wrappers that never ends is cut off, not followed for ever.
        Exception deep = new FormatException("bottom");
        for (var i = 0; i < 100; i++) deep = new TargetInvocationException(deep);
        Assert.Matches("^[0-9a-f]{8}$", ErrorFingerprint.Of(deep));
    }
}
