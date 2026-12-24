namespace EternitiesMap.Packs.Settings;

public interface IUserSettingsStore
{
    /// <summary>Never throws; a broken file yields defaults plus a warning.</summary>
    (UserSettings Settings, string? Warning) Load();

    /// <summary>The last <see cref="Load"/>'s warning in <paramref name="language"/>; null when there was none, or
    /// when the store only has the text <see cref="Load"/> returned.</summary>
    string? WarningIn(System.Globalization.CultureInfo language) => null;

    /// <summary>Writes the settings.</summary>
    /// <exception cref="IOException">The file or its folder couldn't be written (disk full, locked, bad path).</exception>
    /// <exception cref="UnauthorizedAccessException">The file or its folder isn't writable.</exception>
    void Save(UserSettings s);
}
