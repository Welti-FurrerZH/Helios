using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Domain.Salutations;

/// <summary>Die Texte einer Anrede in einer Sprache.</summary>
/// <param name="Language">Sprache der Texte.</param>
/// <param name="Name">Anrede, wie sie vor dem Namen steht, z. B. «Herr» (Altsystem: Text 1).</param>
/// <param name="LetterForm">Briefanrede, z. B. «Sehr geehrter Herr» (Altsystem: Text 2).</param>
public readonly record struct SalutationText(LanguageCode Language, string Name, string LetterForm);
