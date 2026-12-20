using EternitiesMap.Core.Cards;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.Packs.Loading;

/// <param name="Cards">Excludes unsupported and invalid cards.</param>
/// <param name="RequiredOptionByCardId">Card id (without pack prefix) → required option id.</param>
public sealed record LoadedPack(PackManifest Manifest, string SourceName, string Folder,
    IReadOnlyList<CardDef> Cards, IReadOnlyList<string> Warnings,
    IReadOnlyDictionary<string, string> RequiredOptionByCardId);

public sealed record PackLoadFailure(string SourceName, string Folder, string Error);
