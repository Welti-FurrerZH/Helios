namespace Helios.Shared.Application.Business;

/// <summary>
/// Art eines Geschäftsbelegs, wie Offerte, Dossier und Auftrag sie untereinander nennen:
/// Bezug in Journal und Sprüngen, Art und Bezug eines Checklistenschritts.
/// </summary>
/// <remarks>
/// Die Zahlenwerte sind die Nummern der Spalten «Anwendung» und «Referenz» der
/// Checklistenpunkte des Altsystems (Geschäftskern-Vertrag, Abschnitt 3). Sie stehen in
/// gespeicherten Daten und dürfen sich nicht ändern.
/// </remarks>
public enum BusinessDocumentKind
{
    /// <summary>Dossier (Modul Projekt).</summary>
    Dossier = 1,

    /// <summary>Offerte (Modul Offerten).</summary>
    Offer = 10,

    /// <summary>Auftrag (Modul Aufträge).</summary>
    Order = 15,

    /// <summary>Rechnung (Modul Rechnungen).</summary>
    Invoice = 35,
}
