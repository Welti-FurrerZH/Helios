namespace Helios.Modules.Warehouse.Domain.Locations;

/// <summary>
/// Die änderbaren Felder eines Lagerorts, wie die Eigenschaften-Dialoge sie senden (Entwurf «Lager»
/// 2.1, 3.1). Welche Felder eine Art trägt, entscheidet <see cref="StorageLocation"/>; Felder, die
/// zur Art nicht passen, werden nicht gespeichert.
/// </summary>
public sealed record StorageLocationData
{
    /// <summary>Name (Arten 1 bis 4 Pflicht); bei Container und Liftvan der Text («Name», <c>strText</c>).</summary>
    public string Name { get; init; } = "";

    /// <summary>Nummer (nur Container und Liftvan, dort Pflicht).</summary>
    public string Number { get; init; } = "";

    /// <summary>Volumen in m³ (Arten 2 bis 6).</summary>
    public decimal VolumeM3 { get; init; }

    /// <summary>Bereich des Lagerhauses (nur Art 1).</summary>
    public Guid? DepartmentId { get; init; }

    /// <summary>«Kunde» des Lagerhauses (nur Art 1).</summary>
    public Guid? CustomerId { get; init; }

    /// <summary>Strasse 1 (nur Art 1).</summary>
    public string Street1 { get; init; } = "";

    /// <summary>Strasse 2 (nur Art 1).</summary>
    public string Street2 { get; init; } = "";

    /// <summary>PLZ (nur Art 1).</summary>
    public string PostalCode { get; init; } = "";

    /// <summary>Ort (nur Art 1).</summary>
    public string City { get; init; } = "";

    /// <summary>Land (nur Art 1).</summary>
    public Guid? CountryId { get; init; }

    /// <summary>Telefon (nur Art 1).</summary>
    public string Phone { get; init; } = "";

    /// <summary>Telefax (nur Art 1).</summary>
    public string Fax { get; init; } = "";

    /// <summary>«Reparatur» (nur Art 1).</summary>
    public bool IsRepair { get; init; }

    /// <summary>«OZL» – offenes Zolllager (nur Art 4).</summary>
    public bool IsBonded { get; init; }

    /// <summary>«ZFL» – Zollfreilager (nur Art 4).</summary>
    public bool IsFreeZone { get; init; }

    /// <summary>«Reservieren» (nur Art 4).</summary>
    public bool IsReserved { get; init; }

    /// <summary>Länge in m (nur Container und Liftvan).</summary>
    public decimal LengthM { get; init; }

    /// <summary>Breite in m (nur Container und Liftvan).</summary>
    public decimal BreadthM { get; init; }

    /// <summary>Höhe in m (nur Container und Liftvan).</summary>
    public decimal HeightM { get; init; }
}
