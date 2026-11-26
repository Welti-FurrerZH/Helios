using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Domain.Contracts;

/// <summary>Titel und Text eines Textblocks in einer Sprache.</summary>
/// <param name="Language">Sprache der Texte.</param>
/// <param name="Title">Titel des Textblocks als reiner Text (Altsystem: Text 1); er steht in den Auswahllisten.</param>
/// <param name="Text">
/// Vertragstext als formatierter Text nach <c>docs/druck/formatierte-texte.md</c> (Altsystem:
/// Text 2, dort RTF); er wird auf Dokumente gedruckt.
/// </param>
public readonly record struct ContractBlockText(LanguageCode Language, string Title, string Text);
