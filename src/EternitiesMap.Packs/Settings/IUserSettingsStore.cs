namespace EternitiesMap.Packs.Settings;

public interface IUserSettingsStore
{
    /// <summary>Never throws; a broken file yields defaults plus a warning.</summary>
    (UserSettings Settings, string? Warning) Load();

    void Save(UserSettings s);
}
