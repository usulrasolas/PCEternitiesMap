using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Services;

public sealed class RedactorTests
{
    private static readonly Redactor Linux = new("/home/annika", "annika", ignoreCase: false);
    private static readonly Redactor Windows = new(@"C:\Users\Annika", "Annika", ignoreCase: true);

    [Fact]
    public void Home_IsReplaced_InEitherSeparatorStyle()
    {
        Assert.Equal("open ~/.local/share/EternitiesMap/packs/x failed", Linux.Redact("open /home/annika/.local/share/EternitiesMap/packs/x failed"));
        Assert.Equal(@"~\AppData\Roaming\EternitiesMap\logs", Windows.Redact(@"C:\Users\Annika\AppData\Roaming\EternitiesMap\logs"));
        Assert.Equal("file:///~/AppData/x.png", Windows.Redact("file:///C:/Users/Annika/AppData/x.png"));
        Assert.Equal(@"~\packs", Linux.Redact(@"\home\annika\packs"));
    }

    [Fact]
    public void Home_AsJsonWritesIt_WithDoubledBackslashes_IsReplaced()
    {
        Assert.Equal("""{"Folder":"~\\packs"}""", Windows.Redact("""{"Folder":"C:\\Users\\Annika\\packs"}"""));
    }

    [Fact]
    public void Home_CaseIsIgnoredOnlyWhereTheFileSystemIgnoresIt()
    {
        Assert.Equal(@"~\x", Windows.Redact(@"c:\users\ANNIKA\x"));
        Assert.Equal("/HOME/ANNIKA/x", Linux.Redact("/HOME/ANNIKA/x"));
    }

    [Fact]
    public void Home_AtTheEnd_InQuotes_AndBeforePunctuation_IsReplaced()
    {
        Assert.Equal("~", Linux.Redact("/home/annika"));
        Assert.Equal("'~' and \"~\": ~, ~.", Linux.Redact("'/home/annika' and \"/home/annika\": /home/annika, /home/annika."));
        Assert.Equal("~/", new Redactor("/home/annika/", "annika", false).Redact("/home/annika/"));
    }

    [Fact]
    public void Home_AsTheStartOfALongerName_IsLeftToTheUserNameRule()
    {
        // Somebody else's folder: not this home, and "annika" is not a whole word in it.
        Assert.Equal("/home/annikas-backup/x", Linux.Redact("/home/annikas-backup/x"));
        Assert.Equal("/home/annika2/x", Linux.Redact("/home/annika2/x"));
    }

    [Fact]
    public void UserName_AsAPathSegmentOrAWholeWord_IsReplaced()
    {
        Assert.Equal("/mnt/data/<user>/packs", Linux.Redact("/mnt/data/annika/packs"));
        Assert.Equal(@"D:\Games\<user>\packs", Windows.Redact(@"D:\Games\annika\packs"));
        Assert.Equal("owner <user>; <user>'s file", Linux.Redact("owner annika; annika's file"));
        Assert.Equal("/run/user/<user>.lock", Linux.Redact("/run/user/annika.lock"));
    }

    [Fact]
    public void UserName_InsideAnotherWord_IsNotReplaced()
    {
        Assert.Equal("Hannikas annikaX _annika annika_ Xannika", Linux.Redact("Hannikas annikaX _annika annika_ Xannika"));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("user")]
    [InlineData("Admin")]
    [InlineData("root")]
    [InlineData("home")]
    [InlineData("")]
    [InlineData(null)]
    public void UserName_TooShortOrACommonWord_IsNotReplaced(string? name)
    {
        var redactor = new Redactor("/somewhere/else", name, ignoreCase: true);
        const string text = "the ab user is admin at /root/home; nothing to see";
        Assert.Equal(text, redactor.Redact(text));
    }

    [Fact]
    public void UserName_WithRegexCharacters_IsMatchedLiterally()
    {
        var redactor = new Redactor(@"C:\Users\j.doe (work)", "j.doe (work)", ignoreCase: true);
        Assert.Equal(@"~\x and jxdoe (work) and <user>", redactor.Redact(@"C:\Users\j.doe (work)\x and jxdoe (work) and j.doe (work)"));
    }

    [Fact]
    public void Home_ThatIsNoRealHome_IsNotReplaced()
    {
        foreach (var home in new[] { "/", "C:\\", "C:", "", "   ", null })
            Assert.Equal("/usr/lib/x C:\\Windows\\y", new Redactor(home, null, true).Redact("/usr/lib/x C:\\Windows\\y"));
    }

    [Fact]
    public void Players_BecomeNumbers_InTheOrderGiven()
    {
        Assert.Equal("Players: Player 1, Player 2; active: Player 2", Redactor.None.Redact("Players: Ann, Bob; active: Bob", ["Ann", "Bob"]));
    }

    [Fact]
    public void Players_WholeWordsOnly_AnyCase_AndBeforeAnApostrophe()
    {
        var text = Redactor.None.Redact("Ann's turn. ANN rolled; ann planeswalks. Annual plan, Joann, Ann_1.", ["Ann"]);
        Assert.Equal("Player 1's turn. Player 1 rolled; Player 1 planeswalks. Annual plan, Joann, Ann_1.", text);
    }

    [Fact]
    public void Players_OverlappingNames_TheLongestWins()
    {
        // "Annabel" is never read as "Ann" + "abel", nor "Annabel Lee" as "Annabel" + " Lee".
        Assert.Equal("Player 1 then Player 2 then Player 3 Player 1",
            Redactor.None.Redact("Ann then Annabel then Annabel Lee Ann", ["Ann", "Annabel", "Annabel Lee"]));
    }

    [Fact]
    public void Players_RegexCharactersInNames_AreMatchedLiterally()
    {
        var names = new[] { "A.B", "(Zed)", "x+y*", "[k]", "a|b", @"back\slash", "$dollar^" };
        var text = @"A.B AxB (Zed) x+y* xxy [k] k a|b back\slash $dollar^";
        Assert.Equal("Player 1 AxB Player 2 Player 3 xxy Player 4 k Player 5 Player 6 Player 7", Redactor.None.Redact(text, names));
    }

    [Fact]
    public void Players_NamedLikeTheReplacement_AreNotReplacedTwice()
    {
        // One pass: "Bob" → "Player 1" is not then read as the player called "Player 1".
        Assert.Equal("Player 1 and Player 2", Redactor.None.Redact("Bob and Player 1", ["Bob", "Player 1"]));
        Assert.Equal("Player 1 1", Redactor.None.Redact("Player 1", ["Player"]));
    }

    [Fact]
    public void Players_ShortNamesBlanksAndDuplicates_AreSkipped_AndKeepTheOthersNumbers()
    {
        var names = new[] { "A", "", "  ", null!, "Bob", "bob", " Cy " };
        Assert.Equal("A and Player 5 and Player 5 and Player 7", Redactor.None.Redact("A and Bob and BOB and Cy", names));
    }

    [Fact]
    public void EmptyAndNullInputs_GiveEmptyOrUnchangedText()
    {
        Assert.Equal("", Linux.Redact(null));
        Assert.Equal("", Linux.Redact(""));
        Assert.Equal("", Linux.Redact(null, ["Ann"]));
        Assert.Equal("text", Linux.Redact("text", null));
        Assert.Equal("text", Linux.Redact("text", []));
        Assert.Equal("text", Redactor.None.Redact("text", ["", "x"]));
    }

    [Fact]
    public void AllThree_Together()
    {
        var text = Linux.Redact("Ann opened /home/annika/packs/mine as annika; Bob watched", ["Bob", "Ann"]);
        Assert.Equal("Player 2 opened ~/packs/mine as <user>; Player 1 watched", text);
    }

    [Fact]
    public void Failure_GivesTheTextBack_UnderALineThatSaysSo()
    {
        // A list that throws when read stands in for anything going wrong inside.
        var text = Linux.Redact("Ann at /home/annika", new ThrowingList());
        var lines = text.Split(Environment.NewLine);
        // What could be done is kept: the home folder is gone even though the names could not be read.
        Assert.Equal("REDACTION INCOMPLETE: could not take out the player names (InvalidOperationException). Read this part before sharing it.", lines[0]);
        Assert.Equal("Ann at ~", lines[1]);
        Assert.True(Redactor.IsIncomplete(text));
        Assert.False(Redactor.IsIncomplete(Linux.Redact("Ann at /home/annika", ["Ann"])));
        Assert.DoesNotContain("the names: Ann", text); // never the exception's own message
    }

    [Theory]
    [InlineData("core", "at EternitiesMap.Core.Game.Roll()")]
    [InlineData("system", "System.IO.FileNotFoundException: no file")]
    [InlineData("game", "at EternitiesMap.Core.Game.Roll()")]
    public void UserName_ThatIsALinkOfADottedName_LeavesTheStackTraceAlone(string user, string frame) =>
        Assert.Equal(frame, new Redactor("/home/" + user, user, ignoreCase: true).Redact(frame));

    [Theory]
    [InlineData("System", "System.IO.FileNotFoundException: no file")]
    [InlineData("Core", "at EternitiesMap.Core.Game.Roll()")]
    public void PlayerName_ThatIsALinkOfADottedName_LeavesTheStackTraceAlone(string player, string frame) =>
        Assert.Equal(frame, Linux.Redact(frame, [player]));

    [Fact]
    public void Names_BeforeAFileExtensionOrAtTheEndOfASentence_AreStillReplaced()
    {
        Assert.Equal("/run/user/<user>.lock and /tmp/<user>.png", Linux.Redact("/run/user/annika.lock and /tmp/annika.png"));
        Assert.Equal("/mnt/.<user>/x", Linux.Redact("/mnt/.annika/x"));
        Assert.Equal("It was Player 1. Player 1.png, then Player 1.", Linux.Redact("It was Ann. Ann.png, then Ann.", ["Ann"]));
    }

    [Fact]
    public void ProfileFolderName_ThatDiffersFromTheUserName_IsTakenOutToo_AlsoOutsideTheHomeFolder()
    {
        var redactor = new Redactor(@"C:\Users\annik", "Annika Smith", ignoreCase: true);
        Assert.Equal(@"D:\backup\<user>\x", redactor.Redact(@"D:\backup\annik\x"));
        Assert.Equal("owner <user>", redactor.Redact("owner Annika Smith"));
    }

    [Fact]
    public void PercentEncodedPaths_AreTakenOut()
    {
        var redactor = new Redactor(@"C:\Users\Annika Smith", "Annika Smith", ignoreCase: true);
        Assert.Equal("file:///~/x.png", redactor.Redact("file:///C:/Users/Annika%20Smith/x.png"));
        Assert.Equal("file:///D:/<user>/x.png", redactor.Redact("file:///D:/Annika%20Smith/x.png"));
    }

    [Fact]
    public void PlayerName_OfOneCharacter_IsSkippedOnlyWhenItIsALatinLetterOrDigit()
    {
        Assert.Equal("Player 1 rolled; A did not; 7 neither", Linux.Redact("明 rolled; A did not; 7 neither", ["明", "A", "7"]));
    }

    [Fact]
    public void PlayerName_LongerThanTheCap_IsMatchedByItsStart_AndDoesNotFail()
    {
        var name = new string('x', 500);
        var text = Linux.Redact("it was " + name, [name]);
        Assert.False(Redactor.IsIncomplete(text));
        Assert.StartsWith("it was ", text);
    }

    [Fact]
    public void ForThisMachine_NeverThrows_AndRedactsThisHome()
    {
        var redactor = Redactor.ForThisMachine();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
        var text = redactor.Redact(Path.Combine(home, "somewhere", "file.txt"));
        if (home.TrimEnd('/', '\\').Length >= 4) Assert.StartsWith("~", text);
        Assert.EndsWith("file.txt", text);
    }

    private sealed class ThrowingList : IReadOnlyList<string>
    {
        public int Count => throw new InvalidOperationException("the names: Ann");
        public string this[int index] => throw new InvalidOperationException();
        public IEnumerator<string> GetEnumerator() => throw new InvalidOperationException();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => throw new InvalidOperationException();
    }
}
