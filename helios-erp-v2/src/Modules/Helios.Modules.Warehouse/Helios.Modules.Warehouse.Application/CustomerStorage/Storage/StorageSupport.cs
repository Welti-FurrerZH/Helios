using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Storage;

/// <summary>Grenzen der Maske «Kundenlager».</summary>
public static class StorageLimits
{
    /// <summary>Vorgabe der Seitengrösse.</summary>
    public const int DefaultPageSize = PagedQuery.DefaultPageSize;

    /// <summary>Grösste Seite.</summary>
    public const int MaxPageSize = PagedQuery.MaxPageSize;

    /// <summary>Höchstzahl Dossiers der Suche (P-W1, Vertrag K-6; aus der Re.-Nr. über P-W4).</summary>
    public const int MaxDossierIds = 200;

    /// <summary>Höchstzahl Aufträge aus der Suche über die Güter (5.1 (b)).</summary>
    public const int MaxGoodsOrderIds = 500;

    /// <summary>Höchstzahl Ids je Aufruf eines Ports.</summary>
    public const int MaxIdsPerCall = 200;

    /// <summary>Längster Suchtext (Titel, Eigentümer, Auswahl).</summary>
    public const int MaxSearchLength = 200;

    /// <summary>Höchstzahl Güter je «Speichern» bzw. «Teilauslagerung».</summary>
    public const int MaxGoodsPerCommand = CustomerStorageValues.MaxNewGoods;

    /// <summary>Höchstzahl Zeilen eines Drucks (wie die Listen des Lagers).</summary>
    public const int MaxPrintRows = WarehouseSettings.MaxPrintRows;

    /// <summary>Höchstzahl Journalzeilen, die ein Druck liest.</summary>
    public const int MaxPrintJournalRows = 50_000;

    /// <summary>
    /// Höchstzahl Lagermiete-Zeilen, die Liste 12 liest (Schutz). Gedruckt werden höchstens <see cref="MaxPrintRows"/>
    /// Tabellenzeilen; die Filter «Lagerbox» und «Lager» wirken erst nach dem Lesen und brauchen darum mehr Zeilen.
    /// </summary>
    public const int MaxOccupancyLines = MaxPrintJournalRows;

    /// <summary>Sprache der Artikeltexte.</summary>
    public const string Language = "de";
}

/// <summary>Eigene Regelnamen der Maske (neben <see cref="CustomerStorageRuleNames"/> des Kerns).</summary>
public static class StorageRuleNames
{
    /// <summary>Das Dossier des Auftrags ist gelöscht (R-KL-10).</summary>
    public const string DossierDeleted = CustomerStorageRuleNames.StoragePrefix + "dossier_deleted";

    /// <summary>Der Auftrag hat keinen Kunden (R-KL-11).</summary>
    public const string OrderWithoutCustomer = CustomerStorageRuleNames.StoragePrefix + "order_without_customer";

    /// <summary>Die gewählte Lagermiete-Zeile gehört nicht zu diesem Auftrag.</summary>
    public const string LineOfOtherOrder = CustomerStorageRuleNames.StoragePrefix + "line_of_other_order";

    /// <summary>Ein Gut steht zweimal in einem Befehl.</summary>
    public const string GoodTwice = CustomerStorageRuleNames.StoragePrefix + "good_twice";

    /// <summary>Ein Gut an Lager hängt nicht an einer Lagermiete-Zeile dieses Auftrags.</summary>
    public const string GoodOfOtherOrder = CustomerStorageRuleNames.StoragePrefix + "good_of_other_order";

    /// <summary>Der Druck hätte zu viele Zeilen.</summary>
    public const string TooManyRows = CustomerStorageRuleNames.StoragePrefix + "too_many_rows";

    /// <summary>Das PDF lässt sich nicht erstellen.</summary>
    public const string NotPrintable = CustomerStorageRuleNames.StoragePrefix + "not_printable";

    /// <summary>Der gewählte Ort ist kein sichtbares Lagerhaus (Liste 12).</summary>
    public const string WarehouseNotSelectable = CustomerStorageRuleNames.StoragePrefix + "warehouse_not_selectable";
}

/// <summary>Fehler der Maske, die der Kern nicht kennt.</summary>
public static class StorageErrors
{
    /// <summary>R-KL-10: Das Dossier des Auftrags ist gelöscht.</summary>
    public static BusinessRuleError DossierDeleted() =>
        CustomerStorageErrors.Rule(StorageRuleNames.DossierDeleted, "Das Dossier des Auftrags ist gelöscht; ein Lagermiete-Konto wird nicht eröffnet.");

    /// <summary>R-KL-10: Auf einem Auftrag eines gelöschten Dossiers wird nicht eingelagert (Auslagern bleibt möglich).</summary>
    public static BusinessRuleError DossierDeletedNoStoreIn() =>
        CustomerStorageErrors.Rule(
            StorageRuleNames.DossierDeleted,
            "Das Dossier des Auftrags ist gelöscht; es wird nichts mehr eingelagert. Auslagern und Umlagern bleiben möglich.");

    /// <summary>R-KL-11: Ohne Kunden kein Konto.</summary>
    public static BusinessRuleError OrderWithoutCustomer() =>
        CustomerStorageErrors.Rule(StorageRuleNames.OrderWithoutCustomer, "Der Auftrag hat keinen Kunden; bitte zuerst im Auftrag den Kunden setzen.");

    /// <summary>Die gewählte Zeile ist keine Lagermiete-Zeile dieses Auftrags.</summary>
    public static BusinessRuleError LineOfOtherOrder() =>
        CustomerStorageErrors.Rule(StorageRuleNames.LineOfOtherOrder, "Die gewählte Lagermiete-Zeile gehört nicht zu diesem Auftrag. Bitte neu laden.");

    /// <summary>R-KL-17: Auf einer geschlossenen Zeile wird nicht gebucht und nicht eingelagert (F-KL-06).</summary>
    public static BusinessRuleError LineClosed(string message) => CustomerStorageErrors.Rule(RentalRules.LineClosed, message);

    /// <summary>R-KL-18: «Konto öffnen» nur für eine geschlossene Zeile.</summary>
    public static BusinessRuleError LineNotClosed() =>
        CustomerStorageErrors.Rule(RentalRules.LineNotClosed, "Die Lagermiete-Zeile ist nicht geschlossen.");

    /// <summary>Ein Gut steht zweimal im Befehl.</summary>
    public static BusinessRuleError GoodTwice() =>
        CustomerStorageErrors.Rule(StorageRuleNames.GoodTwice, "Ein Gut steht mehrmals in der Liste. Bitte neu laden.");

    /// <summary>Ein Gut an Lager hängt an einer Lagermiete-Zeile eines anderen Auftrags (oder an keiner).</summary>
    public static BusinessRuleError GoodOfOtherOrder(string caption) =>
        CustomerStorageErrors.Rule(
            StorageRuleNames.GoodOfOtherOrder,
            $"Das Gut ist nicht für diesen Auftrag an Lager ({caption}). Bitte neu laden.");

    /// <summary>Der Druck hätte zu viele Zeilen.</summary>
    public static BusinessRuleError TooManyRows(int max) =>
        CustomerStorageErrors.Rule(StorageRuleNames.TooManyRows, $"Die Liste hätte mehr als {max} Zeilen. Bitte einschränken.");

    /// <summary>Das PDF lässt sich nicht erstellen.</summary>
    public static BusinessRuleError NotPrintable(string reason) =>
        CustomerStorageErrors.Rule(StorageRuleNames.NotPrintable, $"Das PDF lässt sich nicht erstellen: {reason}");

    /// <summary>Liste 12: Der gewählte Ort ist kein sichtbares Lagerhaus.</summary>
    public static BusinessRuleError WarehouseNotSelectable() =>
        CustomerStorageErrors.Rule(StorageRuleNames.WarehouseNotSelectable, "Das gewählte Lager ist kein Lagerhaus im eigenen Bereich.");

    /// <summary>Der Auftrag ist nicht angeschlossen (P-W1).</summary>
    public static BusinessRuleError OrdersUnavailable() => IntegrationErrors.Unavailable(UnavailableCustomerStorageOrderDirectory.PortName);

    /// <summary>Die Rechnung ist nicht angeschlossen (P-W4).</summary>
    public static BusinessRuleError InvoicesUnavailable() => IntegrationErrors.Unavailable(UnavailableCustomerStorageInvoiceLookup.PortName);
}

/// <summary>Eine Lagermiete-Zeile (Art 2) mit ihrem Konto, verfolgt für einen Befehl.</summary>
/// <param name="Line">Die Zeile.</param>
/// <param name="Account">Das Konto der Art «Kundenlager».</param>
internal sealed record StorageLineContext(RentAccountLine Line, RentAccount Account);

/// <summary>Recht, Sichtbereich und Laden für die Abfragen und Befehle der Maske.</summary>
internal static class StorageAccess
{
    /// <summary>
    /// Sichtbereich (A-KL-12, Gesamtplan G-W09): Administratoren und Benutzer ohne bekannten Bereich sehen alle
    /// Bereiche, die übrigen nur Aufträge ihres Bereichs.
    /// </summary>
    public static bool CanSee(WarehouseScope scope, Guid departmentId) => scope.SeesAll || scope.DepartmentId == departmentId;

    /// <summary>
    /// Der Auftrag über P-W1: vorhanden, nicht gelöscht, im Sichtbereich; alles andere ist «nicht gefunden». Ohne
    /// angeschlossenen Auftrag «nicht verfügbar».
    /// </summary>
    public static async Task<Result<StorageRentOrder>> LoadOrderAsync(
        ICustomerStorageOrderDirectory orders,
        WarehouseScope scope,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        if (!orders.IsAvailable)
        {
            return Result.Fail<StorageRentOrder>(StorageErrors.OrdersUnavailable());
        }

        if (orderId == Guid.Empty)
        {
            return Result.Fail<StorageRentOrder>(CustomerStorageErrors.OrderNotFound(orderId));
        }

        var found = (await orders.GetRentOrdersAsync([orderId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(order => order.Id == orderId);
        return found is null || found.IsDeleted || !CanSee(scope, found.DepartmentId)
            ? Result.Fail<StorageRentOrder>(CustomerStorageErrors.OrderNotFound(orderId))
            : Result.Ok(found);
    }

    /// <summary>
    /// Eine Lagermiete-Zeile für einen Befehl: vorhanden, Konto der Art «Kundenlager» (Art 1 bucht nur das Mietkonto,
    /// Gesamtplan 2.2), Auftragsbereich im Sichtbereich – sonst «nicht gefunden», auch vor der Versionsmarke; dann
    /// die Versionsmarke (409), wenn eine erwartet ist.
    /// </summary>
    public static async Task<Result<StorageLineContext>> LoadLineAsync(
        IRentAccountLineRepository lines,
        IRentAccountRepository accounts,
        WarehouseScope scope,
        Guid lineId,
        uint? expectedVersion,
        bool withEntries,
        CancellationToken cancellationToken)
    {
        var line = lineId == Guid.Empty
            ? null
            : withEntries
                ? await lines.GetWithEntriesAsync(RentAccountLineId.From(lineId), cancellationToken).ConfigureAwait(false)
                : await lines.GetByIdAsync(RentAccountLineId.From(lineId), cancellationToken).ConfigureAwait(false);
        if (line is null || line.IsDeleted)
        {
            return Result.Fail<StorageLineContext>(CustomerStorageErrors.LineNotFound(lineId));
        }

        var account = await accounts.GetByIdAsync(line.AccountId, cancellationToken).ConfigureAwait(false);
        if (account is null || account.Kind != RentAccountKind.CustomerStorage || !CanSee(scope, line.DepartmentId))
        {
            return Result.Fail<StorageLineContext>(CustomerStorageErrors.LineNotFound(lineId));
        }

        return expectedVersion is null || line.Version == expectedVersion
            ? Result.Ok(new StorageLineContext(line, account))
            : Result.Fail<StorageLineContext>(CustomerStorageErrors.ConcurrentChange());
    }

    /// <summary>
    /// R-KL-10: Ist das Dossier gelöscht? Über P-W2; ohne Dossier, ohne Anschluss oder unbekannt: nein. Gefragt nur vor
    /// einer Einlagerung (Auslagern und Umlagern bleiben möglich, damit eingelagerte Güter das Lager verlassen können).
    /// </summary>
    public static async Task<bool> IsDossierDeletedAsync(IWarehouseNames names, Guid? dossierId, CancellationToken cancellationToken)
    {
        if (dossierId is not { } id || id == Guid.Empty || !names.IsAvailable)
        {
            return false;
        }

        var dossiers = await names.GetDossiersAsync([id], cancellationToken).ConfigureAwait(false);
        return dossiers.Any(dossier => dossier.Id == id && dossier.IsDeleted);
    }

    /// <summary>Lagermiete-Positionen (Gruppenart 3 mit Kennzeichen), nicht gelöscht (R-KL-10, R-KL-12).</summary>
    public static bool IsOpenStorageRentPosition(StorageRentPosition position) =>
        !position.IsDeleted && position.IsWarehouseRent && position.GroupTypeNumber == RentLineRules.RentGroupType;

    /// <summary>Seite ab 1.</summary>
    public static int Page(int page) => Math.Max(1, page);

    /// <summary>Seitengrösse zwischen 1 und <see cref="StorageLimits.MaxPageSize"/>.</summary>
    public static int PageSize(int pageSize) => pageSize < 1 ? StorageLimits.DefaultPageSize : Math.Min(pageSize, StorageLimits.MaxPageSize);
}

/// <summary>Namen, Adressen, Dossiers und Artikel über P-W2 und den Artikelkatalog, in Blöcken zu 200 Ids.</summary>
internal static class StorageNames
{
    public static async Task<Dictionary<Guid, WarehouseCustomer>> CustomersAsync(
        IWarehouseNames names,
        IEnumerable<Guid?> ids,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WarehouseCustomer>();
        if (!names.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in Chunks(ids))
        {
            foreach (var customer in await names.GetCustomersAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result.TryAdd(customer.Id, customer);
            }
        }

        return result;
    }

    public static async Task<Dictionary<Guid, WarehouseDossier>> DossiersAsync(
        IWarehouseNames names,
        IEnumerable<Guid?> ids,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WarehouseDossier>();
        if (!names.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in Chunks(ids))
        {
            foreach (var dossier in await names.GetDossiersAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result.TryAdd(dossier.Id, dossier);
            }
        }

        return result;
    }

    public static async Task<string> AddressAsync(IWarehouseNames names, Guid? addressId, CancellationToken cancellationToken)
    {
        if (!names.IsAvailable || addressId is not { } id || id == Guid.Empty)
        {
            return string.Empty;
        }

        var addresses = await names.GetAddressesAsync([id], cancellationToken).ConfigureAwait(false);
        return addresses.FirstOrDefault(address => address.Id == id)?.Line ?? string.Empty;
    }

    public static async Task<Dictionary<Guid, WarehouseItem>> ItemsAsync(
        IWarehouseItemCatalog items,
        IEnumerable<Guid> ids,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WarehouseItem>();
        if (!items.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in Chunks(ids.Select(id => (Guid?)id)))
        {
            foreach (var item in await items.GetManyAsync(chunk, StorageLimits.Language, cancellationToken).ConfigureAwait(false))
            {
                result.TryAdd(item.Id, item);
            }
        }

        return result;
    }

    /// <summary>Kopf des Auftrags (Gruppe «Auftrag», Druck): Kunde, Adresse des Auftrags (sonst des Kunden), Dossier.</summary>
    public static async Task<StorageOrderHeaderDto> HeaderAsync(IWarehouseNames names, StorageRentOrder order, CancellationToken cancellationToken)
    {
        var customers = await CustomersAsync(names, [order.CustomerId], cancellationToken).ConfigureAwait(false);
        var customer = order.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId) : null;
        var dossiers = await DossiersAsync(names, [order.DossierId], cancellationToken).ConfigureAwait(false);
        var dossier = order.DossierId is { } dossierId ? dossiers.GetValueOrDefault(dossierId) : null;
        var address = await AddressAsync(names, order.CustomerAddressId ?? customer?.AddressId, cancellationToken).ConfigureAwait(false);
        return new StorageOrderHeaderDto(
            order.Id,
            order.Number,
            order.DossierId,
            dossier?.Number,
            order.CustomerId,
            customer?.Name ?? string.Empty,
            address,
            order.DepartmentId,
            order.CreatedBy,
            order.CreatedAt,
            order.ModifiedBy,
            order.ModifiedAt);
    }

    private static IEnumerable<Guid[]> Chunks(IEnumerable<Guid?> ids) =>
        ids.Where(id => id is { } value && value != Guid.Empty)
            .Select(id => id!.Value)
            .Distinct()
            .Chunk(StorageLimits.MaxIdsPerCall);
}
