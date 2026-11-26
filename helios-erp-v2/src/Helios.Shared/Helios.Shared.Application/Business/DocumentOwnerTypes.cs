namespace Helios.Shared.Application.Business;

/// <summary>
/// Besitzer-Schlüssel der Dokumentablage: der Teil <c>OwnerType</c> des Besitzers
/// <c>(OwnerType, OwnerId)</c> (Geschäftskern-Vertrag, Abschnitt 3 und Vorarbeit V-12).
/// </summary>
/// <remarks>
/// Die Werte stehen in gespeicherten Daten und dürfen sich nicht ändern. Im Altsystem tragen
/// die Besitzer Nummern: Offerte 78, Dossier 71, Auftrag und Etappe 57 und 64.
/// </remarks>
public static class DocumentOwnerTypes
{
    /// <summary>Dokumente einer Offerte.</summary>
    public const string Offer = "offer";

    /// <summary>Dokumente eines Dossiers.</summary>
    public const string Dossier = "dossier";

    /// <summary>Dokumente eines Auftrags.</summary>
    public const string Order = "order";

    /// <summary>Dokumente einer Etappe eines Auftrags.</summary>
    public const string OrderTask = "order-task";
}
