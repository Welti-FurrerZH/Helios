namespace Helios.Modules.Order.Domain.Calculation;

/// <summary>
/// Zuordnung der alten Ressourcenschlüssel einer Zuteilung (<c>tblOrderTaskResource</c>) für die
/// Übernahme. Das Original führt Agentur-Ressourcen in derselben Spalte wie eigene, mit
/// <c>intResourceID = intTempResourceID + 100000</c>.
/// </summary>
/// <remarks>
/// Fundstelle: <c>docs/geschaeft/auftrag-entwurf.md</c>, Abschnitt 3.5.
/// Original: <c>usp_ORDE_GetTempResourceForTempGroup.sql:78</c>,
/// <c>usp_ORDE_LL_InitOrderTaskAll.sql:447</c>, <c>:455</c>, <c>:482</c>,
/// <c>usp_EMPL_GetEmployeeAndTempresourceListByUser.sql:44</c>.
/// </remarks>
public static class LegacyResourceKey
{
    /// <summary>Versatz der Agentur-Ressourcen im alten Schlüssel.</summary>
    public const int AgencyOffset = 100_000;

    /// <summary>Alte Art 1 (<c>intResourceType</c>): Mitarbeiter bzw. Agenturmitarbeiter.</summary>
    public const int LegacyEmployeeType = 1;

    /// <summary>Alte Art 2 (<c>intResourceType</c>): Fahrzeug bzw. Agenturfahrzeug.</summary>
    public const int LegacyVehicleType = 2;

    /// <summary>Art der Zuteilung im Nachbau (<c>ResourceKind</c>): Mitarbeiter.</summary>
    public const int EmployeeKind = 1;

    /// <summary>Art der Zuteilung im Nachbau: Fahrzeug.</summary>
    public const int VehicleKind = 2;

    /// <summary>Art der Zuteilung im Nachbau: Agenturmitarbeiter.</summary>
    public const int AgencyEmployeeKind = 3;

    /// <summary>Art der Zuteilung im Nachbau: Agenturfahrzeug.</summary>
    public const int AgencyVehicleKind = 4;

    /// <summary>
    /// Ordnet einen alten Schlüssel zu: Art 1 und Schlüssel unter 100'000 → Mitarbeiter; Art 1 und
    /// über 100'000 → Agenturmitarbeiter mit altem Schlüssel <c>Schlüssel − 100000</c>; Art 2
    /// entsprechend Fahrzeug bzw. Agenturfahrzeug. Genau 100'000 fällt im Original in keinen Fall
    /// (Agentur-Ressource ohne Schlüssel); ebenso ergeben ein Schlüssel ≤ 0 und eine unbekannte Art
    /// keine Zuordnung. Die Übernahme meldet solche Zeilen.
    /// </summary>
    /// <param name="resourceType">Alte Art (<c>intResourceType</c>).</param>
    /// <param name="resourceId">Alter Schlüssel (<c>intResourceID</c>).</param>
    /// <returns>Art im Nachbau und alter Schlüssel in der Tabelle dieser Art, oder <c>null</c>.</returns>
    public static (int Kind, int LegacyId)? Map(int resourceType, int resourceId)
    {
        if (resourceId <= 0 || resourceId == AgencyOffset)
        {
            return null;
        }

        var isAgency = resourceId > AgencyOffset;
        var legacyId = isAgency ? resourceId - AgencyOffset : resourceId;
        return resourceType switch
        {
            LegacyEmployeeType => (isAgency ? AgencyEmployeeKind : EmployeeKind, legacyId),
            LegacyVehicleType => (isAgency ? AgencyVehicleKind : VehicleKind, legacyId),
            _ => null,
        };
    }
}
