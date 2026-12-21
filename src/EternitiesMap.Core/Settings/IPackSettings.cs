namespace EternitiesMap.Core.Settings;

public interface IPackSettings
{
    string? Get(string packId, string settingId);
}
