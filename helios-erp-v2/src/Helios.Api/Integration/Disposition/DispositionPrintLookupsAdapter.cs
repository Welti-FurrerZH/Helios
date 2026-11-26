using Helios.Modules.Disposition.Application.Printing.Ports;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Types;
using MediatR;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IDispositionPrintLookups"/> (Disposition, Drucklisten →
/// Systemverwaltung; Geschäftskern-Vertrag M-4): Bezeichnungen der Typwerte über
/// <see cref="ListTypeValues"/> und Namen der Standorte über <see cref="ListDepartmentOptions"/>,
/// je auch gelöschte, damit alte Einträge beschriftet bleiben. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Der Port hat keinen Fehlerkanal: Scheitert eine Abfrage, bleibt das Verzeichnis leer, und der
/// Adapter protokolliert eine Warnung.
/// </remarks>
internal sealed class DispositionPrintLookupsAdapter(ISender sender, ILogger<DispositionPrintLookupsAdapter> logger)
    : IDispositionPrintLookups
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, string>> GetTypeNamesAsync(int typeGroup, CancellationToken cancellationToken)
    {
        var values = await sender.Send(new ListTypeValues(typeGroup, IncludeDeleted: true), cancellationToken);
        if (values.IsFailed)
        {
            logger.LogWarning("Drucklisten der Disposition: Die Werte der Typgruppe {TypeGroup} liessen sich nicht lesen.", typeGroup);
            return new Dictionary<int, string>();
        }

        // Eine Nummer kann gelöscht und neu vergeben sein: der nicht gelöschte Wert gewinnt.
        var names = new Dictionary<int, string>();
        foreach (var value in values.Value.OrderBy(value => value.IsDeleted))
        {
            names.TryAdd(value.Number, value.Name);
        }

        return names;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, string>> GetLocationNamesAsync(CancellationToken cancellationToken)
    {
        var departments = await sender.Send(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
        if (departments.IsFailed)
        {
            logger.LogWarning("Drucklisten der Disposition: Die Standorte der Bereiche liessen sich nicht lesen.");
            return new Dictionary<Guid, string>();
        }

        var names = new Dictionary<Guid, string>();
        foreach (var location in departments.Value.SelectMany(department => department.Locations))
        {
            names.TryAdd(location.Id, location.Name);
        }

        return names;
    }
}
