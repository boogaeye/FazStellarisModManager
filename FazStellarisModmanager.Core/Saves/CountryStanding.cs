namespace FazStellarisModmanager.Core.Saves;

/// <summary>
/// What conditions ask about a country besides its techs and holdings. Read for player countries only.
/// <see cref="Variables"/> are the event variables set on the country (case-insensitive); <see cref="CrisisLevels"/> every level of its
/// crisis path reached so far; <see cref="FounderClass"/> the species class of its founder species; <see cref="Megastructures"/> the types
/// it owns. <see cref="IsCustodian"/> and <see cref="IsEmperor"/> say whether it leads the Galactic Community or the Galactic Imperium.
/// </summary>
public sealed record CountryStanding(
    string? GraphicalCulture,
    bool IsNomadic,
    IReadOnlyDictionary<string, double> Variables,
    IReadOnlyList<string> PolicyFlags,
    IReadOnlyList<string> CrisisLevels,
    bool IsSubject,
    bool HasSubjects,
    bool InFederation,
    bool IsCustodian,
    bool IsEmperor,
    string? FounderClass,
    IReadOnlyList<string> Megastructures);
