using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.DossierOrders;

/// <summary>
/// Identität der Verknüpfung eines Auftrags mit seinem Dossier (Altsystem: <c>tblProjectDetail.intProjectDID</c>
/// mit Typ 15).
/// </summary>
/// <remarks>
/// Angelegt im Paket «Dossier-Kern», damit die Pakete «Checkliste und Schritte» und «Aufträge im
/// Dossier» gleichzeitig dagegen bauen können (Entwurf «Dossier», 8.2). Die Entität
/// <c>DossierOrder</c> selbst gehört dem Paket «Aufträge im Dossier».
/// </remarks>
public readonly record struct DossierOrderId(Guid Value) : IGuidStronglyTypedId<DossierOrderId>
{
    public static DossierOrderId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static DossierOrderId New() => new(Guid.CreateVersion7());

    public static DossierOrderId From(Guid value) => new(value);

    public static DossierOrderId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out DossierOrderId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new DossierOrderId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
