using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Positionen der Offerten und ihre Kopfbeträge als Summen (Befehl
/// <c>offer-positions</c>; Entwurf Offerte, Abschnitt 7, Reihenfolge 2).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Gelesen werden <c>tblQuotationDetail.json</c> und <c>tblQuotationAmounts.json</c> (Abfragen unter
/// <c>exports/offer-positions.*.sql</c>), nach <c>intQuotationID</c> sortiert und Zeile für Zeile.
/// Vorher «offers» ausführen: Bearbeitet werden nur Offerten, die im neuen System übernommen sind;
/// der Probelauf dieses Befehls setzt deshalb einen gespeicherten Lauf von «offers» voraus.
/// </item>
/// <item>
/// Art, Artikelnummer, Bezeichnung (Sprache der Offerte), Einheit, Schalter und MwSt.-Code kommen
/// aus dem heutigen Artikel (Befehl «items»): Art aus der Artikelgruppe, Lagermiete bei Art 3 mit
/// Kennzeichen; Art 5, 8, 9 oder ohne Artikel «Übrige». Die Beträge werden unverändert übernommen
/// und nicht neu gerechnet; <c>offer_totals</c> erhält die Kopfbeträge mit <c>IsLegacySnapshot</c>,
/// MwSt. leer.
/// </item>
/// <item>
/// Wiederholbar über den Schlüssel des Altsystems. Positionen und Summen einer Offerte werden nur
/// nachgeführt, solange ihre Summen noch die der Übernahme sind (nicht neu gerechnet) und die
/// Zeile seit der Übernahme unberührt ist; im Altsystem gelöschte, unberührte Positionen werden als
/// gelöscht gekennzeichnet.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, nie Inhalte.</item>
/// </list>
/// </remarks>
public static class OfferPositionImport
{
    public const string Command = "offer-positions";

    public const string PositionFile = "tblQuotationDetail.json";

    public const string AmountsFile = "tblQuotationAmounts.json";

    /// <summary>Offerten je Speichervorgang.</summary>
    public const int BlockSize = 500;

    private const string Tables = "tblQuotationDetail, tblQuotation (Beträge)";

    private const string OfferKey = "intQuotationID";

    private const string PositionKey = "intQuotationDID";

    private const string StageKey = "intQuotationTaskID";

    private static readonly string[] PositionExcluded = [nameof(OfferPosition.OfferId), nameof(OfferPosition.StageId)];

    /// <summary>Führt die Übernahme aus und gibt den Exit-Code zurück (0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen).</summary>
    public static async Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);

        var report = new OfferImportReport { Command = Command, Tables = Tables, DryRun = dryRun };
        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var directory = Path.GetFullPath(exportDirectory);
            foreach (var file in new[] { PositionFile, AmountsFile })
            {
                if (!File.Exists(Path.Combine(directory, file)))
                {
                    throw new InvalidDataException($"Die Datei '{Path.Combine(directory, file)}' fehlt.");
                }
            }

            var context = services.GetRequiredService<QuotationDbContext>();
            var offers = await LoadOffersAsync(context, tenantId, cancellationToken);
            if (offers.Count == 0)
            {
                throw new InvalidDataException("Im neuen System gibt es keine übernommenen Offerten. Zuerst den Befehl «offers» ausführen.");
            }

            var items = await LoadItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken);
            if (items.Count == 0)
            {
                throw new InvalidDataException("Im neuen System gibt es keine übernommenen Artikel. Zuerst den Befehl «items» ausführen.");
            }

            var session = new Session
            {
                Context = context,
                TenantId = tenantId,
                DryRun = dryRun,
                Items = items,
                Report = report,
            };

            await ImportAsync(session, directory, offers, cancellationToken);
            session.Notes.WriteTo(report);
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return 1;
        }

        return await OfferImportRun.FinishAsync(report, reportPath, cancellationToken);
    }

    private static async Task ImportAsync(Session session, string directory, List<OfferTarget> offers, CancellationToken cancellationToken)
    {
        await using var positionRows = OfferJsonRows<LegacyOfferPositionRow>.Open(Path.Combine(directory, PositionFile), LegacyOfferPositionRow.Parse, cancellationToken);
        await using var amountRows = OfferJsonRows<LegacyOfferAmountsRow>.Open(Path.Combine(directory, AmountsFile), LegacyOfferAmountsRow.Parse, cancellationToken);
        var positions = new OfferSortedGroups<LegacyOfferPositionRow>(positionRows, row => row.OfferLegacyId, OfferKey);
        var amounts = new OfferSortedGroups<LegacyOfferAmountsRow>(amountRows, row => row.OfferLegacyId, OfferKey);

        var block = new List<Bundle>(BlockSize);
        foreach (var offer in offers)
        {
            session.Report.SourceRows++;
            var amount = await amounts.TakeAsync(offer.LegacyId);
            if (amount.Count > 1)
            {
                throw new InvalidDataException($"{AmountsFile} enthält intQuotationID {offer.LegacyId} mehrfach.");
            }

            block.Add(new Bundle(offer, amount.Count == 1 ? amount[0] : null, await positions.TakeAsync(offer.LegacyId)));
            if (block.Count >= BlockSize)
            {
                await ProcessBlockAsync(session, block, cancellationToken);
                block.Clear();
            }
        }

        if (block.Count > 0)
        {
            await ProcessBlockAsync(session, block, cancellationToken);
        }

        await positions.DrainAsync();
        await amounts.DrainAsync();
        session.Notes.Count("tblQuotationDetail: Zeilen gelesen", positions.ReadRows);
        session.Notes.Count("tblQuotationDetail: Zeilen ohne übernommene Offerte (übergangen)", positions.SkippedRows);
        session.Notes.Count("tblQuotationAmounts: Zeilen ohne übernommene Offerte (übergangen)", amounts.SkippedRows);
    }

    private static async Task ProcessBlockAsync(Session session, List<Bundle> block, CancellationToken cancellationToken)
    {
        var context = session.Context;
        var state = await LoadBlockAsync(session, block, cancellationToken);
        var outcomes = block.Select(bundle => Apply(session, bundle, state)).ToList();

        if (!session.DryRun && context.ChangeTracker.HasChanges())
        {
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is DbUpdateException or ConcurrencyConflictException)
            {
                context.ChangeTracker.Clear();
                foreach (var bundle in block)
                {
                    await RetryAloneAsync(session, bundle, cancellationToken);
                }

                return;
            }
        }

        foreach (var outcome in outcomes)
        {
            Commit(session, outcome);
        }

        context.ChangeTracker.Clear();
    }

    private static async Task RetryAloneAsync(Session session, Bundle bundle, CancellationToken cancellationToken)
    {
        var context = session.Context;
        var outcome = Apply(session, bundle, await LoadBlockAsync(session, [bundle], cancellationToken));
        try
        {
            if (context.ChangeTracker.HasChanges())
            {
                await context.SaveChangesAsync(cancellationToken);
            }

            Commit(session, outcome);
        }
        catch (Exception exception) when (exception is DbUpdateException or ConcurrencyConflictException)
        {
            session.Report.Failed++;
            session.Notes.Add($"Speichern gescheitert ({OfferImportRun.SaveFailureReason(exception)}); Positionen nicht übernommen", OfferKey, bundle.Offer.LegacyId);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private static void Commit(Session session, Outcome outcome)
    {
        session.Notes.Merge(outcome.Notes);
        switch (outcome.Kind)
        {
            case OutcomeKind.Imported:
                session.Report.Imported++;
                break;
            case OutcomeKind.Refreshed:
                session.Report.Refreshed++;
                break;
            case OutcomeKind.Skipped:
                session.Report.Skipped++;
                break;
            case OutcomeKind.Failed:
                session.Report.Failed++;
                break;
            default:
                session.Report.Unchanged++;
                break;
        }
    }

    /// <summary>Etappen, gespeicherte Positionen und Summen eines Blocks (Positionen und Summen verfolgt).</summary>
    private static async Task<BlockState> LoadBlockAsync(Session session, List<Bundle> block, CancellationToken cancellationToken)
    {
        var context = session.Context;
        var stageIds = block.SelectMany(bundle => bundle.Positions).Select(row => row.StageLegacyId).Where(id => id > 0).Distinct().ToList();
        var stages = stageIds.Count == 0
            ? new Dictionary<int, StageTarget>()
            : (await context.Set<OfferStage>()
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(stage => stage.TenantId == session.TenantId && stage.LegacyId != null && stageIds.Contains(stage.LegacyId!.Value))
                    .Select(stage => new { LegacyId = stage.LegacyId!.Value, stage.Id, stage.OfferId, stage.IsDeleted })
                    .ToListAsync(cancellationToken))
                .GroupBy(stage => stage.LegacyId)
                .ToDictionary(group => group.Key, group => new StageTarget(group.First().Id.Value, group.First().OfferId.Value, group.First().IsDeleted));

        var positionIds = block.SelectMany(bundle => bundle.Positions).Select(row => row.Id).ToList();
        var positions = positionIds.Count == 0
            ? new Dictionary<int, OfferPosition>()
            : (await context.Set<OfferPosition>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(position => position.TenantId == session.TenantId && position.LegacyId != null && positionIds.Contains(position.LegacyId!.Value))
                    .ToListAsync(cancellationToken))
                .GroupBy(position => position.LegacyId!.Value)
                .ToDictionary(group => group.Key, group => group.First());

        var totalsIds = block.Select(bundle => OfferTotalsId.From(bundle.Offer.Id.Value)).ToList();
        var totals = (await context.Set<OfferTotals>()
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(entry => totalsIds.Contains(entry.Id))
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.OfferId);

        return new BlockState(stages, positions, totals);
    }

    // ---- Eine Offerte -----------------------------------------------------------------------

    private static Outcome Apply(Session session, Bundle bundle, BlockState state)
    {
        var offer = bundle.Offer;
        var outcome = new Outcome();
        if (offer.IsDeleted)
        {
            outcome.Kind = OutcomeKind.Skipped;
            outcome.Notes.Count("Offerten im neuen System gelöscht (Positionen übergangen)");
            return outcome;
        }

        if (offer.IsOrdered)
        {
            outcome.Kind = OutcomeKind.Skipped;
            outcome.Notes.Add("In einen Auftrag umgewandelt; Positionen und Summen nicht nachgeführt", OfferKey, offer.LegacyId);
            return outcome;
        }

        var storedTotals = state.Totals.GetValueOrDefault(offer.Id.Value);
        if (storedTotals is { IsLegacySnapshot: false })
        {
            // Im neuen System neu gerechnet: Positionen und Summen gehören jetzt dem neuen System.
            if (bundle.Positions.Any(row => !row.IsDeleted && !state.Positions.ContainsKey(row.Id)))
            {
                outcome.Notes.Add("Im neuen System neu gerechnet; neue Positionen des Altsystems nicht übernommen", OfferKey, offer.LegacyId);
            }

            return outcome;
        }

        List<PreparedPosition> prepared;
        try
        {
            // Zuerst alle Positionen bilden: Lehnt die Domäne einen Wert ab, ist noch nichts geändert.
            prepared = Prepare(session, bundle, state, outcome.Notes);
        }
        catch (DomainException exception)
        {
            outcome.Kind = OutcomeKind.Failed;
            outcome.Notes.Add($"Von der Domäne abgelehnt ({exception.Message}); Positionen nicht übernommen", OfferKey, offer.LegacyId);
            return outcome;
        }

        var changes = ApplyTotals(session, bundle, storedTotals, outcome);
        var (added, refreshed) = ApplyPositions(session, bundle, state, prepared, outcome);
        var isFirst = storedTotals is null && bundle.Positions.TrueForAll(row => !state.Positions.ContainsKey(row.Id));
        outcome.Kind = changes + added + refreshed == 0
            ? OutcomeKind.Unchanged
            : isFirst ? OutcomeKind.Imported : OutcomeKind.Refreshed;
        return outcome;
    }

    /// <summary>Bildet die nicht gelöschten Positionen einer Offerte; ändert noch nichts.</summary>
    private static List<PreparedPosition> Prepare(Session session, Bundle bundle, BlockState state, OfferImportNotes notes)
    {
        var offer = bundle.Offer;
        var result = new List<PreparedPosition>();
        var seenItems = new HashSet<(Guid StageId, PriceLineKind Kind, Guid ItemId)>();
        var duplicateStages = new SortedSet<int>();

        // Reihenfolge je Etappe: nach dem Schlüssel des Altsystems (das Original lädt nach Schlüssel).
        var active = bundle.Positions.Where(row => !row.IsDeleted).OrderBy(row => row.StageLegacyId).ThenBy(row => row.Id).ToList();
        var previousStage = int.MinValue;
        var sortOrder = 0;
        foreach (var row in active)
        {
            sortOrder = row.StageLegacyId == previousStage ? sortOrder + 1 : 1;
            previousStage = row.StageLegacyId;

            if (!state.Stages.TryGetValue(row.StageLegacyId, out var stage) || stage.OfferId != offer.Id.Value)
            {
                notes.Add("intQuotationTaskID: Etappe nicht übernommen oder einer anderen Offerte; Position nicht übernommen", PositionKey, row.Id, row.StageLegacyId > 0 ? row.StageLegacyId : null);
                continue;
            }

            if (stage.IsDeleted)
            {
                notes.Add("Etappe im neuen System gelöscht; Position nicht übernommen", PositionKey, row.Id);
                continue;
            }

            var fresh = Build(session, row, offer, stage, sortOrder, notes);
            if (fresh.ItemId != Guid.Empty && !seenItems.Add((fresh.StageId, fresh.Kind, fresh.ItemId)))
            {
                duplicateStages.Add(row.StageLegacyId);
            }

            result.Add(new PreparedPosition(row, fresh));
        }

        foreach (var stageLegacyId in duplicateStages)
        {
            notes.Add("Derselbe Artikel mehrmals in derselben Etappe und Art (unverändert übernommen)", StageKey, stageLegacyId);
        }

        return result;
    }

    private static int ApplyTotals(Session session, Bundle bundle, OfferTotals? stored, Outcome outcome)
    {
        var offer = bundle.Offer;
        if (bundle.Amounts is not { } amounts)
        {
            outcome.Notes.Add("Kopfbeträge fehlen im Export; Summen nicht übernommen", OfferKey, offer.LegacyId);
            return 0;
        }

        var fresh = OfferTotals.FromLegacy(
            offer.Id.Value,
            new PriceAmounts(amounts.NetFlatRate, amounts.DiscountAmount, 0m, 0m, 0m, amounts.GrossFlatRate),
            new PriceAmounts(amounts.NetFlatRateForeign, amounts.DiscountAmountForeign, 0m, 0m, 0m, amounts.GrossFlatRateForeign),
            offer.CurrencyId,
            offer.ExchangeRate,
            offer.DiscountPercent);

        if (stored is null)
        {
            fresh.SetTenant(session.TenantId);
            session.Context.Set<OfferTotals>().Add(fresh);
            outcome.Notes.Count("Summen übernommen");
            return 1;
        }

        if (!OfferImportStamps.IsUntouchedSinceImport(stored.ModifiedBy))
        {
            return 0;
        }

        var changes = OfferEntitySync.CopyValues(session.Context.Entry(stored), fresh);
        if (changes > 0)
        {
            outcome.Notes.Count("Summen nachgeführt");
        }

        return changes > 0 ? 1 : 0;
    }

    private static (int Added, int Refreshed) ApplyPositions(Session session, Bundle bundle, BlockState state, List<PreparedPosition> prepared, Outcome outcome)
    {
        var context = session.Context;
        var added = 0;
        var refreshed = 0;
        foreach (var (row, fresh) in prepared)
        {
            if (state.Positions.TryGetValue(row.Id, out var stored))
            {
                if (stored.IsDeleted)
                {
                    outcome.Notes.Add("Position im neuen System gelöscht; nicht nachgeführt", PositionKey, row.Id);
                }
                else if (OfferImportStamps.IsUntouchedSinceImport(stored.ModifiedBy))
                {
                    if (OfferEntitySync.CopyValues(context.Entry(stored), fresh, PositionExcluded) > 0)
                    {
                        refreshed++;
                        outcome.Notes.Count("Positionen nachgeführt");
                    }
                }
                else if (OfferEntitySync.CopyValues(context.Entry(stored), fresh, PositionExcluded, apply: false) > 0)
                {
                    outcome.Notes.Add("Position im neuen System seit der Übernahme geändert; nicht nachgeführt", PositionKey, row.Id);
                }

                continue;
            }

            fresh.SetTenant(session.TenantId);
            OfferImportStamps.Apply(fresh, row.Stamp);
            context.Set<OfferPosition>().Add(fresh);
            outcome.Notes.Count("Positionen übernommen");
            added++;
        }

        // Im Altsystem gelöschte Positionen: unberührt als gelöscht kennzeichnen.
        foreach (var row in bundle.Positions.Where(row => row.IsDeleted))
        {
            if (state.Positions.TryGetValue(row.Id, out var stored)
                && !stored.IsDeleted
                && OfferImportStamps.IsUntouchedSinceImport(stored.ModifiedBy))
            {
                stored.MarkDeleted(
                    row.Stamp.UpdatedAt is { } updatedAt ? OfferImportStamps.ToOffset(updatedAt) : session.StartedAt,
                    OfferImportStamps.ModifiedBy(row.Stamp));
                refreshed++;
                outcome.Notes.Count("Positionen als gelöscht gekennzeichnet");
            }
        }

        return (added, refreshed);
    }

    /// <summary>Bildet eine Position aus den Altdaten und dem heutigen Artikel; Beträge unverändert.</summary>
    private static OfferPosition Build(Session session, LegacyOfferPositionRow row, OfferTarget offer, StageTarget stage, int sortOrder, OfferImportNotes notes)
    {
        PriceLineKind kind;
        OfferPositionItem item;
        if (row.ItemLegacyId > 0 && session.Items.TryGetValue(row.ItemLegacyId, out var target))
        {
            kind = OfferLegacyMapping.KindOf(target.GroupTypeNumber, target.IsWarehouseRent);
            if (kind == PriceLineKind.Other)
            {
                notes.Add("Artikelgruppe ohne Art oder der Art 5, 8 oder 9; als «Übrige» übernommen", PositionKey, row.Id);
            }

            item = new OfferPositionItem(target.Id, target.Number, target.NameIn(offer.Language), target.UnitNumber, target.IsDiscountAllowed, target.IsFlatPrice, target.VatCodeId);
        }
        else
        {
            kind = PriceLineKind.Other;
            item = new OfferPositionItem(Guid.Empty, string.Empty, string.Empty, 0, IsDiscountAllowed: false, IsFlatPrice: false, VatCodeId: null);
            notes.Add("intItemID: Artikel gibt es im neuen System nicht; ohne Artikel als «Übrige» übernommen", PositionKey, row.Id, row.ItemLegacyId > 0 ? row.ItemLegacyId : null);
        }

        var discount = OfferLegacyMapping.ClampPercent(row.DiscountPercent, out var clamped);
        if (clamped)
        {
            notes.Add("decDiscount ausserhalb 0 bis 100 oder mit mehr als zwei Stellen; begrenzt übernommen", PositionKey, row.Id);
        }

        if (kind == PriceLineKind.Fee && (row.DiscountAmount != 0m || row.DiscountAmountForeign != 0m))
        {
            notes.Add("Gebührenzeile mit Rabattbetrag ungleich 0 (F-06; unverändert übernommen)", PositionKey, row.Id);
        }

        if (row.HasFurtherDiscounts)
        {
            notes.Add("decDiscAmount2 bis 4 ungleich 0 (Rabatte 2 bis 4 entfallen, F-01; Betrag unverändert)", PositionKey, row.Id);
        }

        if (row.StatusNumber != 0)
        {
            notes.Add("intStatus der Position gesetzt (nicht übernommen)", PositionKey, row.Id);
        }

        return OfferPosition.FromLegacy(
            OfferPositionId.New(),
            offer.Id.Value,
            stage.Id,
            row.Id,
            kind,
            sortOrder,
            item,
            new OfferPositionValues(row.Quantity, row.Period, row.UnitPrice, row.UnitPriceForeign, discount),
            new PriceAmounts(row.NetAmount, row.DiscountAmount, 0m, 0m, 0m, row.TotalAmount),
            new PriceAmounts(row.NetAmountForeign, row.DiscountAmountForeign, 0m, 0m, 0m, row.TotalAmountForeign));
    }

    // ---- Daten des neuen Systems ------------------------------------------------------------

    private static async Task<List<OfferTarget>> LoadOffersAsync(QuotationDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var offers = await context.Set<Offer>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(offer => offer.TenantId == tenantId && offer.LegacyId != null)
            .Select(offer => new
            {
                LegacyId = offer.LegacyId!.Value,
                offer.Id,
                offer.Language,
                offer.CurrencyId,
                offer.ExchangeRate,
                offer.DiscountPercent,
                offer.IsDeleted,
                offer.OrderedAt,
            })
            .ToListAsync(cancellationToken);

        return offers
            .OrderBy(offer => offer.LegacyId)
            .Select(offer => new OfferTarget(offer.LegacyId, offer.Id, offer.Language, offer.CurrencyId, offer.ExchangeRate, offer.DiscountPercent, offer.IsDeleted, offer.OrderedAt is not null))
            .ToList();
    }

    private static async Task<Dictionary<int, ItemTarget>> LoadItemsAsync(ItemDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var groups = (await context.Set<ItemGroup>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(group => group.TenantId == tenantId)
                .Select(group => new { group.Id, group.TypeNumber, group.IsWarehouseRent })
                .ToListAsync(cancellationToken))
            .ToDictionary(group => group.Id);

        var items = await context.Set<ItemDefinition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.LegacyId != null)
            .Select(item => new
            {
                LegacyId = item.LegacyId!.Value,
                item.Id,
                item.Number,
                item.Name,
                item.NameFr,
                item.NameIt,
                item.NameEn,
                item.UnitNumber,
                item.IsDiscountAllowed,
                item.IsFlatPrice,
                item.VatCodeDomesticId,
                item.GroupId,
            })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, ItemTarget>();
        foreach (var item in items)
        {
            var group = item.GroupId is { } groupId && groups.TryGetValue(groupId, out var found) ? found : null;
            result.TryAdd(item.LegacyId, new ItemTarget(
                item.Id.Value,
                item.Number,
                item.Name,
                item.NameFr,
                item.NameIt,
                item.NameEn,
                item.UnitNumber,
                item.IsDiscountAllowed,
                item.IsFlatPrice,
                item.VatCodeDomesticId,
                group?.TypeNumber,
                group?.IsWarehouseRent ?? false));
        }

        return result;
    }

    private enum OutcomeKind
    {
        Unchanged,
        Imported,
        Refreshed,
        Skipped,
        Failed,
    }

    /// <summary>Eine übernommene Offerte mit dem, was ihre Positionen und Summen brauchen.</summary>
    private sealed record OfferTarget(int LegacyId, OfferId Id, string Language, Guid? CurrencyId, decimal ExchangeRate, decimal DiscountPercent, bool IsDeleted, bool IsOrdered);

    private sealed record StageTarget(Guid Id, Guid OfferId, bool IsDeleted);

    /// <summary>Der heutige Artikel einer Position.</summary>
    private sealed record ItemTarget(
        Guid Id,
        string Number,
        string Name,
        string NameFr,
        string NameIt,
        string NameEn,
        int UnitNumber,
        bool IsDiscountAllowed,
        bool IsFlatPrice,
        Guid? VatCodeId,
        int? GroupTypeNumber,
        bool IsWarehouseRent)
    {
        /// <summary>Bezeichnung in der Sprache der Offerte, ersatzweise Deutsch.</summary>
        public string NameIn(string language)
        {
            var text = language switch
            {
                "fr" => NameFr,
                "it" => NameIt,
                "en" => NameEn,
                _ => Name,
            };
            return string.IsNullOrWhiteSpace(text) ? Name : text;
        }
    }

    private sealed record Bundle(OfferTarget Offer, LegacyOfferAmountsRow? Amounts, List<LegacyOfferPositionRow> Positions);

    private sealed record BlockState(
        Dictionary<int, StageTarget> Stages,
        Dictionary<int, OfferPosition> Positions,
        Dictionary<Guid, OfferTotals> Totals);

    /// <summary>Eine nicht gelöschte Position des Altsystems und die aus ihr gebildete Entität.</summary>
    private sealed record PreparedPosition(LegacyOfferPositionRow Row, OfferPosition Fresh);

    private sealed class Outcome
    {
        public OutcomeKind Kind { get; set; } = OutcomeKind.Unchanged;

        public OfferImportNotes Notes { get; } = new();
    }

    private sealed class Session
    {
        public required QuotationDbContext Context { get; init; }

        public required Guid TenantId { get; init; }

        public required bool DryRun { get; init; }

        public required Dictionary<int, ItemTarget> Items { get; init; }

        public required OfferImportReport Report { get; init; }

        public OfferImportNotes Notes { get; } = new();

        public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
    }
}
