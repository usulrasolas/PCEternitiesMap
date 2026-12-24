using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace EternitiesMap.App.Controls;

/// <summary>
/// The Planewalker title font lists the accented letters but draws nothing for them ("Ph nomene"), so the usual
/// font fallback never happens. Text with such a letter is set in the interface font instead.
/// </summary>
public static class TitleFonts
{
    private static readonly FontFamily Title = new("avares://EternitiesMap.App/Assets/Fonts#Planewalker");

    public static bool CanDraw(string text) => !text.Any(c => c > 127 && char.IsLetter(c));

    /// <summary>The font for one piece of text, such as a player's name.</summary>
    public static readonly IValueConverter For =
        new FuncValueConverter<string?, FontFamily>(text => CanDraw(text ?? "") ? Title : FontFamily.Default);

    /// <summary>Replaces the TitleFont resource within <paramref name="view"/> when a heading of the language needs it.</summary>
    public static void Apply(Control view)
    {
        string[] headings =
        [
            Strings.StartMenu_TabGameModes, Strings.StartMenu_TabSettings, Strings.StartMenu_TabPhenomena,
            Strings.StartMenu_TabCardSets, Strings.StartMenu_TabPlayers, Strings.StartMenu_TabCredits,
            Strings.StartMenu_NewGame, Strings.Board_PersistentPhenomena, Strings.Log_Title,
        ];
        if (!headings.All(CanDraw)) view.Resources["TitleFont"] = FontFamily.Default;
    }
}
