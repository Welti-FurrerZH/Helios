using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Domain.Countries;

/// <summary>Der Name eines Landes in einer Sprache.</summary>
/// <param name="Language">Sprache des Namens.</param>
/// <param name="Name">Name des Landes, z. B. «Schweiz» oder «Suisse».</param>
public readonly record struct CountryName(LanguageCode Language, string Name);
