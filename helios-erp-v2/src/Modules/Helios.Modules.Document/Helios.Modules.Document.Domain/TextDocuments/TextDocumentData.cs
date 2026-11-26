namespace Helios.Modules.Document.Domain.TextDocuments;

/// <summary>
/// Die Angaben eines Dokuments, wie sie erfasst werden. Die Domäne prüft und bereinigt sie
/// (<see cref="TextDocumentGroup.AddDocument"/>, <see cref="TextDocumentGroup.ChangeDocument"/>).
/// </summary>
/// <param name="SortOrder">Reihenfolge innerhalb der Gruppe.</param>
/// <param name="Language">Sprache der Vorlage (de, fr, it, en); leer, wenn sie für alle Sprachen gilt.</param>
/// <param name="Description">Beschreibung; unter ihr steht das Dokument zur Auswahl.</param>
/// <param name="PathPart">Unterordner unter dem Vorlagenpfad des Bereichs; leer für den Vorlagenpfad selbst.</param>
/// <param name="FileName">Dateiname der Vorlage ohne Verzeichnis.</param>
/// <param name="SourceDirectory">Verzeichnis, in dem die Vorlage bei der Erfassung lag (Feld «Verzeichnis»).</param>
/// <param name="FirstPageTray">Papierschacht der ersten Seite; leer für die Vorgabe des Bereichs.</param>
/// <param name="OtherPagesTray">Papierschacht der Folgeseiten; leer für die Vorgabe des Bereichs.</param>
public sealed record TextDocumentData(
    int SortOrder,
    string? Language,
    string? Description,
    string? PathPart,
    string? FileName,
    string? SourceDirectory = null,
    string? FirstPageTray = null,
    string? OtherPagesTray = null);
