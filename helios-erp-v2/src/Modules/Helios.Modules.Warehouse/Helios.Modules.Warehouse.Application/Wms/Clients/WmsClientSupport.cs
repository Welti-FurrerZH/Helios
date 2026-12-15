using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Wms.Clients;

/// <summary>Gemeinsame Prüfungen und Abbildungen der Lagerkunden (Paket WS).</summary>
public static class WmsClientSupport
{
    /// <summary>Der Lagerkunde fehlt oder ist gelöscht.</summary>
    public static NotFoundError NotFound(Guid id) => new("Lagerkunde", id);

    /// <summary>Gleichzeitige Änderung (Versionsmarke weicht ab).</summary>
    public static ConflictError Changed() =>
        new("Der Lagerkunde wurde inzwischen geändert. Bitte neu laden und die Änderung wiederholen.");

    /// <summary>
    /// WR-02: Hinweis, wenn die Nummer nicht die Kundennummer ist (kein Fehler: Altdaten); <c>null</c> ohne Abweichung
    /// oder ohne bekannten Kunden.
    /// </summary>
    public static string? NumberHint(int clientNumber, WarehouseCustomer? customer) =>
        customer is not null && customer.Number > 0 && customer.Number != clientNumber
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Die Nummer {clientNumber} ist nicht die Kundennummer {customer.Number} des Kunden «{customer.Name}».")
            : null;

    /// <summary>
    /// WR-02: der Kunde besteht, ist nicht gelöscht und aktiv (nur geprüft, wenn der Kundenstamm angeschlossen ist).
    /// </summary>
    public static async Task<Result> EnsureCustomerAsync(IWarehouseNames names, Guid customerId, CancellationToken ct)
    {
        if (!names.IsAvailable)
        {
            return Result.Ok();
        }

        var customers = await names.GetCustomersAsync([customerId], ct).ConfigureAwait(false);
        var customer = customers.FirstOrDefault(candidate => candidate.Id == customerId);
        if (customer is null || customer.IsDeleted)
        {
            return Result.Fail(new NotFoundError("Kunde", customerId));
        }

        return customer.IsActive
            ? Result.Ok()
            : Result.Fail(WarehouseErrors.Rule(
                WmsClientRuleNames.CustomerInactive,
                $"Der Kunde «{customer.Name}» ist nicht aktiv; ein Lagerkunde braucht einen aktiven Kunden."));
    }

    /// <summary>
    /// WR-01: der Bereich besteht und ist nicht gelöscht, die Sparte gehört zu ihm (nur geprüft, wenn die
    /// Systemverwaltung angeschlossen ist).
    /// </summary>
    public static async Task<Result> EnsureDepartmentAsync(IWarehouseNames names, Guid departmentId, Guid branchId, CancellationToken ct)
    {
        if (!names.IsAvailable)
        {
            return Result.Ok();
        }

        var departments = await names.GetDepartmentsAsync(ct).ConfigureAwait(false);
        var department = departments.FirstOrDefault(candidate => candidate.Id == departmentId);
        if (department is null || department.IsDeleted)
        {
            return Result.Fail(WarehouseErrors.Rule(WmsRuleNames.ClientDepartmentRequired, "Bitte einen bestehenden Bereich wählen."));
        }

        return department.Branches.Any(branch => branch.Id == branchId)
            ? Result.Ok()
            : Result.Fail(WarehouseErrors.Rule(
                WmsClientRuleNames.BranchNotOfDepartment,
                $"Die Sparte gehört nicht zum Bereich «{department.Name}»."));
    }

    /// <summary>Die Texte der Eingabe als Texte des Lagerkunden (WR-05); Sprachen prüft die Domäne.</summary>
    public static WmsClientTexts Texts(IReadOnlyList<WmsClientTextDto>? texts)
    {
        var byLanguage = new Dictionary<string, WmsClientTextSet>(StringComparer.Ordinal);
        foreach (var text in texts ?? [])
        {
            if (text is null)
            {
                continue;
            }

            byLanguage[(text.Language ?? string.Empty).Trim().ToLowerInvariant()] = new WmsClientTextSet(
                text.DisplayName ?? string.Empty,
                text.DocumentHeader ?? string.Empty,
                text.Terms ?? string.Empty,
                text.DocumentFooter ?? string.Empty);
        }

        return new WmsClientTexts(byLanguage);
    }

    /// <summary>Die Felder der Eingabe für die Domäne.</summary>
    public static WmsClientData Data(WmsClientInput input) => new(
        input.Number,
        input.Abbreviation ?? string.Empty,
        input.Name ?? string.Empty,
        input.CustomerId,
        input.DepartmentId,
        input.BranchId,
        input.ResponsibleUserId,
        input.ConsultantUserId,
        input.SalesUserId,
        input.OrderChecklistId,
        input.Email ?? string.Empty,
        Texts(input.Texts),
        input.OrderGroup ?? string.Empty,
        input.DefaultDistanceId is { } distance && distance != Guid.Empty ? WmsPriceDistanceId.From(distance) : null,
        input.Notes ?? string.Empty);

    /// <summary>Texte des Lagerkunden, Deutsch zuerst.</summary>
    public static IReadOnlyList<WmsClientTextDto> TextsOf(WmsClient client) =>
        [.. WmsValues.Languages
            .Where(client.Texts.ByLanguage.ContainsKey)
            .Select(language =>
            {
                var set = client.Texts.ByLanguage[language];
                return new WmsClientTextDto(language, set.DisplayName, set.DocumentHeader, set.Terms, set.DocumentFooter);
            })];

    /// <summary>Lagerkunde als Vertragsdatensatz (Kern 6.6).</summary>
    public static WmsClientInfo Info(WmsClient client) => new(
        client.Id.Value,
        client.Number,
        client.Abbreviation,
        client.Name,
        client.Email,
        client.CustomerId,
        client.DepartmentId,
        client.BranchId,
        client.OrderGroup,
        client.IsActive && !client.IsDeleted,
        client.IsDeleted,
        client.LegacyId);
}

/// <summary>Regelnamen der Lagerkunden, die nicht in <see cref="WmsRuleNames"/> stehen.</summary>
public static class WmsClientRuleNames
{
    /// <summary>WR-02: der Kunde ist nicht aktiv.</summary>
    public const string CustomerInactive = "wms.client.customer_inactive";

    /// <summary>WR-01: die Sparte gehört nicht zum Bereich.</summary>
    public const string BranchNotOfDepartment = "wms.client.branch_not_of_department";

    /// <summary>WR-70: die Distanz gehört nicht zum Lagerkunden.</summary>
    public const string DistanceNotOfClient = "wms.client.distance_not_of_client";

    /// <summary>Der Benutzer ist unbekannt.</summary>
    public const string UserUnknown = "wms.user.unknown";
}
