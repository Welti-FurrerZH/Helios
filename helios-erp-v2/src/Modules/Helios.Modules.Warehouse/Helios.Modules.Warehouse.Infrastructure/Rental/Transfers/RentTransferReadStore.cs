using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Transfers;

/// <summary>
/// Umsetzung von <see cref="IRentTransferReadStore"/> über <see cref="WarehouseDbContext"/>: ohne Verfolgung,
/// mit den Filtern des Modells (Mandant, nicht gelöscht), jede Abfrage begrenzt.
/// </summary>
/// <remarks>
/// Die Bedingung der übertragbaren offenen Position steht wörtlich wie im Teilindex
/// <c>ix_rent_account_lines_history</c> (tenant_id, id) where <c>is_closed = false and position_id is not null
/// and item_group_type_number = 3 and is_warehouse_rent = false and quantity &gt; returned_quantity</c>, damit
/// PostgreSQL ihn für die Kundenliste nehmen kann; die Konten über den Primärschlüssel. Die Quellen eines Kunden
/// laufen über <c>ux_rent_accounts_customer_kind</c> und (account_id, tenant_id); die offenen Transfers über
/// (tenant_id, source_dossier_id).
/// </remarks>
internal sealed class RentTransferReadStore(WarehouseDbContext context) : IRentTransferReadStore
{
    /// <summary>Höchstens so viele nicht abgeschlossene Transfers je Quelle werden gelesen (üblich: einer).</summary>
    public const int UnfinishedLimit = 20;

    public async Task<IReadOnlyList<RentTransferCustomerCount>> ListCustomersAsync(CancellationToken cancellationToken)
    {
        var rows = await CustomersQuery(context, RentTransferRules.CustomerLimit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(row => new RentTransferCustomerCount(row.CustomerId, row.Count))];
    }

    public async Task<IReadOnlyList<RentTransferDossierCount>> ListSourceDossiersAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (customerId == Guid.Empty)
        {
            return [];
        }

        var rows = await SourcesQuery(context, customerId, RentTransferRules.SourceLimit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Where(row => row.DossierId is not null).Select(row => new RentTransferDossierCount(row.DossierId!.Value, row.Count))];
    }

    public async Task<IReadOnlyList<Guid>> ListUnfinishedTransferIdsAsync(Guid sourceDossierId, CancellationToken cancellationToken)
    {
        if (sourceDossierId == Guid.Empty)
        {
            return [];
        }

        var ids = await UnfinishedQuery(context, sourceDossierId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. ids.Select(id => id.Value)];
    }

    /// <summary>R-60: Kunde und Zahl der offenen, übertragbaren Positionen mit Dossier (Konto «Miete»).</summary>
    internal static IQueryable<CountRow> CustomersQuery(WarehouseDbContext context, int limit) =>
        (from line in context.Set<RentAccountLine>().AsNoTracking()
         where !line.IsClosed
               && line.PositionId != null
               && line.ItemGroupTypeNumber == RentLineRules.RentGroupType
               && !line.IsWarehouseRent
               && line.Quantity > line.ReturnedQuantity
               && line.DossierId != null
         join account in context.Set<RentAccount>().AsNoTracking() on line.AccountId equals account.Id
         where account.Kind == RentAccountKind.Rent
         group line by account.CustomerId into customer
         orderby customer.Key
         select new CountRow { CustomerId = customer.Key, Count = customer.Count() })
        .Take(Math.Clamp(limit, 1, RentTransferRules.CustomerLimit));

    /// <summary>R-61: Dossier und Zahl der offenen, übertragbaren Positionen im Mietkonto des Kunden.</summary>
    internal static IQueryable<CountRow> SourcesQuery(WarehouseDbContext context, Guid customerId, int limit) =>
        (from account in context.Set<RentAccount>().AsNoTracking()
         where account.CustomerId == customerId && account.Kind == RentAccountKind.Rent
         join line in context.Set<RentAccountLine>().AsNoTracking() on account.Id equals line.AccountId
         where !line.IsClosed
               && line.PositionId != null
               && line.ItemGroupTypeNumber == RentLineRules.RentGroupType
               && !line.IsWarehouseRent
               && line.Quantity > line.ReturnedQuantity
               && line.DossierId != null
         group line by line.DossierId into dossier
         orderby dossier.Key
         select new CountRow { DossierId = dossier.Key, Count = dossier.Count() })
        .Take(Math.Clamp(limit, 1, RentTransferRules.SourceLimit));

    /// <summary>Nicht abgeschlossene Transfers der Quelle (gelöschte filtert das Modell weg).</summary>
    internal static IQueryable<RentTransferId> UnfinishedQuery(WarehouseDbContext context, Guid sourceDossierId) =>
        context.Set<RentTransfer>().AsNoTracking()
            .Where(transfer => transfer.SourceDossierId == sourceDossierId && transfer.State != RentTransferState.Completed)
            .OrderByDescending(transfer => transfer.CreatedAt)
            .Select(transfer => transfer.Id)
            .Take(UnfinishedLimit);

    /// <summary>Gezählte Gruppe (Kunde oder Dossier).</summary>
    internal sealed class CountRow
    {
        public Guid CustomerId { get; init; }

        public Guid? DossierId { get; init; }

        public int Count { get; init; }
    }
}
