using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Verkehrsträger der Offerten mit ihrer Kalkulation (Befehl <c>offer-calculations</c>;
/// Entwurf Offerte, Abschnitt 7, Reihenfolge 3).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Gelesen werden <c>tblQuotationCarrier.json</c> und <c>tblQuotationCalculation.json</c> (Abfragen
/// unter <c>exports/offer-calculations.*.sql</c>), nach <c>intQuotationID</c> sortiert. Vorher
/// «offers» ausführen; bearbeitet werden nur übernommene Offerten.
/// </item>
/// <item>
/// Werte unverändert, nichts wird neu gerechnet; der Kurs der Zeilen kommt gekürzt (F-14). Die
/// Summen des Verkehrsträgers stammen aus den gespeicherten Zeilen (<see cref="OfferLegacyMapping.CarrierTotals"/>);
/// der Handwert am Total aus den Kennzeichen der Zeile «Total». <c>TemplateLineId</c> bleibt leer
/// (A-039); <c>CostSource</c> aus <c>IsServiceItem</c>/<c>IsSellItem</c>; die Etappen aus
/// <c>strSupplier</c>, soweit lesbar (<see cref="OfferLegacyMapping.ParseStageKeys"/>).
/// </item>
/// <item>
/// Wiederholbar über den Schlüssel des Altsystems. Ein Verkehrsträger wird nachgeführt, solange er
/// seit der Übernahme unberührt ist; seine Kalkulation (Zeilen und Summen), solange sie im neuen
/// System nie geändert wurde (Revision 0, alle Zeilen unberührt).
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, nie Inhalte.</item>
/// </list>
/// </remarks>
public static class OfferCalculationImport
{
    public const string Command = "offer-calculations";

    public const string CarrierFile = "tblQuotationCarrier.json";

    public const string CalculationFile = "tblQuotationCalculation.json";

    /// <summary>Offerten je Speichervorgang.</summary>
    public const int BlockSize = 500;

    private const string Tables = "tblQuotationCarrier, tblQuotationCalculation";

    private const string OfferKey = "intQuotationID";

    private const string CarrierKey = "intQuotCarrierID";

    private const string LineKey = "intQuotCalculationID";

    /// <summary>Schattenspalte der Zeile auf ihren Verkehrsträger (<c>OfferCalculationLineConfiguration.CarrierIdProperty</c>).</summary>
    private const string LineCarrierIdProperty = "CarrierId";

    private static readonly string[] CarrierExcluded =
    [
        nameof(OfferCarrier.OfferId), nameof(OfferCarrier.ApprovedByUserId), nameof(OfferCarrier.ApprovedAt),
    ];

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
            foreach (var file in new[] { CarrierFile, CalculationFile })
            {
                if (!File.Exists(Path.Combine(directory, file)))
                {
                    throw new InvalidDataException($"Die Datei '{Path.Combine(directory, file)}' fehlt.");
                }
            }

            var context = services.GetRequiredService<QuotationDbContext>();
            var offers = (await context.Set<Offer>()
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(offer => offer.TenantId == tenantId && offer.LegacyId != null)
                    .Select(offer => new { LegacyId = offer.LegacyId!.Value, offer.Id, offer.IsDeleted, offer.OrderedAt })
                    .ToListAsync(cancellationToken))
                .OrderBy(offer => offer.LegacyId)
                .Select(offer => new OfferTarget(offer.LegacyId, offer.Id, offer.IsDeleted, offer.OrderedAt is not null))
                .ToList();
            if (offers.Count == 0)
            {
                throw new InvalidDataException("Im neuen System gibt es keine übernommenen Offerten. Zuerst den Befehl «offers» ausführen.");
            }

            var session = new Session
            {
                Services = services,
                Context = context,
                TenantId = tenantId,
                DryRun = dryRun,
                Master = await OfferMasterData.LoadAsync(services, tenantId, cancellationToken),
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
        await using var carrierRows = OfferJsonRows<LegacyOfferCarrierRow>.Open(Path.Combine(directory, CarrierFile), LegacyOfferCarrierRow.Parse, cancellationToken);
        await using var lineRows = OfferJsonRows<LegacyOfferCalculationRow>.Open(Path.Combine(directory, CalculationFile), LegacyOfferCalculationRow.Parse, cancellationToken);
        var carriers = new OfferSortedGroups<LegacyOfferCarrierRow>(carrierRows, row => row.OfferLegacyId, OfferKey);
        var lines = new OfferSortedGroups<LegacyOfferCalculationRow>(lineRows, row => row.OfferLegacyId, OfferKey);

        var block = new List<Bundle>(BlockSize);
        foreach (var offer in offers)
        {
            session.Report.SourceRows++;
            var offerCarriers = await carriers.TakeAsync(offer.LegacyId);
            var offerLines = await lines.TakeAsync(offer.LegacyId);
            if (offerCarriers.Count == 0 && offerLines.Count == 0)
            {
                session.Report.Unchanged++;
                continue;
            }

            block.Add(new Bundle(offer, offerCarriers, offerLines));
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

        await carriers.DrainAsync();
        await lines.DrainAsync();
        session.Notes.Count("tblQuotationCarrier: Zeilen gelesen", carriers.ReadRows);
        session.Notes.Count("tblQuotationCarrier: Zeilen ohne übernommene Offerte (übergangen)", carriers.SkippedRows);
        session.Notes.Count("tblQuotationCalculation: Zeilen gelesen", lines.ReadRows);
        session.Notes.Count("tblQuotationCalculation: Zeilen ohne übernommene Offerte (übergangen)", lines.SkippedRows);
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
            session.Notes.Add($"Speichern gescheitert ({OfferImportRun.SaveFailureReason(exception)}); Verkehrsträger nicht übernommen", OfferKey, bundle.Offer.LegacyId);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private static void Commit(Session session, Outcome outcome)
    {
        session.Notes.Merge(outcome.Notes);
        var report = session.Report;
        report.Imported += outcome.Imported;
        report.Refreshed += outcome.Refreshed;
        report.MarkedDeleted += outcome.MarkedDeleted;
        report.Failed += outcome.Failed;
        report.Skipped += outcome.Skipped;
        if (outcome.Imported + outcome.Refreshed + outcome.MarkedDeleted + outcome.Failed + outcome.Skipped == 0)
        {
            report.Unchanged++;
        }
    }

    /// <summary>Etappen der Offerten, gespeicherte Verkehrsträger (verfolgt, mit allen Zeilen) und Adressen eines Blocks.</summary>
    private static async Task<BlockState> LoadBlockAsync(Session session, List<Bundle> block, CancellationToken cancellationToken)
    {
        var context = session.Context;
        var offerIds = block.Select(bundle => bundle.Offer.Id).ToList();
        var stages = (await context.Set<OfferStage>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(stage => stage.TenantId == session.TenantId && stage.LegacyId != null && offerIds.Contains(stage.OfferId))
                .Select(stage => new { LegacyId = stage.LegacyId!.Value, stage.Id, stage.OfferId, stage.IsDeleted })
                .ToListAsync(cancellationToken))
            .GroupBy(stage => stage.LegacyId)
            .ToDictionary(group => group.Key, group => new StageTarget(group.First().Id, group.First().OfferId, group.First().IsDeleted));

        var carrierIds = block.SelectMany(bundle => bundle.Carriers).Select(row => row.Id).ToList();
        var carriers = carrierIds.Count == 0
            ? new Dictionary<int, OfferCarrier>()
            : (await context.Set<OfferCarrier>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(carrier => carrier.TenantId == session.TenantId && carrier.LegacyId != null && carrierIds.Contains(carrier.LegacyId!.Value))
                    .AsSplitQuery()
                    .ToListAsync(cancellationToken))
                .GroupBy(carrier => carrier.LegacyId!.Value)
                .ToDictionary(group => group.Key, group => group.First());

        var carrierRows = block.SelectMany(bundle => bundle.Carriers).Where(row => !row.IsDeleted).ToList();
        var lineRows = block.SelectMany(bundle => bundle.Lines).Where(row => !row.IsDeleted).ToList();
        var parties = await OfferPartyLookups.LoadAsync(
            session.Services,
            session.TenantId,
            carrierRows.Select(row => row.ShippingAddressLegacyId),
            carrierRows.Select(row => row.ShippingContactLegacyId),
            lineRows.Select(row => row.AgentCustomerLegacyId),
            cancellationToken);

        return new BlockState(stages, carriers, parties);
    }

    // ---- Eine Offerte -----------------------------------------------------------------------

    private static Outcome Apply(Session session, Bundle bundle, BlockState state)
    {
        var offer = bundle.Offer;
        var outcome = new Outcome();
        if (offer.IsDeleted)
        {
            outcome.Skipped++;
            outcome.Notes.Count("Offerten im neuen System gelöscht (Verkehrsträger übergangen)");
            return outcome;
        }

        if (offer.IsOrdered)
        {
            outcome.Skipped++;
            outcome.Notes.Add("In einen Auftrag umgewandelt; Verkehrsträger nicht nachgeführt", OfferKey, offer.LegacyId);
            return outcome;
        }

        var carrierIds = bundle.Carriers.Select(row => row.Id).ToHashSet();
        foreach (var orphan in bundle.Lines.Where(line => !line.IsDeleted && !carrierIds.Contains(line.CarrierLegacyId)))
        {
            outcome.Notes.Add("Kalkulationszeile ohne Verkehrsträger im Export; nicht übernommen", LineKey, orphan.Id, orphan.CarrierLegacyId > 0 ? orphan.CarrierLegacyId : null);
        }

        foreach (var row in bundle.Carriers.OrderBy(row => row.Id))
        {
            var carrierLines = bundle.Lines.Where(line => line.CarrierLegacyId == row.Id).ToList();
            state.Carriers.TryGetValue(row.Id, out var stored);
            if (row.IsDeleted)
            {
                MarkDeletedIfUntouched(session, row, stored, outcome);
                continue;
            }

            OfferCarrier fresh;
            try
            {
                fresh = Build(session, offer, row, carrierLines, state, outcome.Notes);
            }
            catch (DomainException exception)
            {
                if (stored is null)
                {
                    outcome.Failed++;
                }

                outcome.Notes.Add($"Von der Domäne abgelehnt ({exception.Message}); Verkehrsträger nicht übernommen bzw. nicht nachgeführt", CarrierKey, row.Id);
                continue;
            }

            if (stored is null)
            {
                Stamp(session, fresh, row, carrierLines);
                session.Context.Set<OfferCarrier>().Add(fresh);
                outcome.Imported++;
                outcome.Notes.Count("Kalkulationszeilen übernommen", fresh.AllLines.Count);
                continue;
            }

            if (stored.IsDeleted)
            {
                outcome.Notes.Add("Verkehrsträger im neuen System gelöscht; nicht nachgeführt", CarrierKey, row.Id);
                continue;
            }

            if (Refresh(session, stored, fresh, row, carrierLines, outcome) > 0)
            {
                outcome.Refreshed++;
            }
        }

        return outcome;
    }

    /// <summary>Führt einen gespeicherten Verkehrsträger nach: Angaben, wenn er unberührt ist; Kalkulation, wenn sie nie geändert wurde.</summary>
    private static int Refresh(Session session, OfferCarrier stored, OfferCarrier fresh, LegacyOfferCarrierRow row, List<LegacyOfferCalculationRow> lines, Outcome outcome)
    {
        var context = session.Context;
        var changes = 0;
        var carrierEntry = context.Entry(stored);
        if (OfferImportStamps.IsUntouchedSinceImport(stored.ModifiedBy))
        {
            changes += OfferEntitySync.CopyValues(carrierEntry, fresh, CarrierExcluded);
        }
        else if (OfferEntitySync.CopyValues(carrierEntry, fresh, CarrierExcluded, apply: false) > 0)
        {
            outcome.Notes.Add("Verkehrsträger im neuen System seit der Übernahme geändert; Angaben nicht nachgeführt", CarrierKey, row.Id);
        }

        var calculationUntouched = stored.Totals.Revision == 0
            && stored.AllLines.All(line => OfferImportStamps.IsUntouchedSinceImport(line.ModifiedBy));
        if (!calculationUntouched)
        {
            outcome.Notes.Add("Kalkulation im neuen System geändert; nicht nachgeführt", CarrierKey, row.Id);
            return changes;
        }

        var totalsEntry = carrierEntry.Reference(carrier => carrier.Totals).TargetEntry;
        if (totalsEntry is not null)
        {
            changes += OfferEntitySync.CopyValues(totalsEntry, fresh.Totals, [nameof(OfferCarrierTotals.Revision)]);
        }

        var storedLines = stored.AllLines.Where(line => line.LegacyId is not null).GroupBy(line => line.LegacyId!.Value).ToDictionary(group => group.Key, group => group.First());
        var lineRows = lines.ToDictionary(line => line.Id);
        foreach (var freshLine in fresh.AllLines)
        {
            var legacyId = freshLine.LegacyId!.Value;
            if (storedLines.TryGetValue(legacyId, out var line))
            {
                if (!line.IsDeleted)
                {
                    changes += OfferEntitySync.CopyValues(context.Entry(line), freshLine);
                }

                continue;
            }

            // Neue Zeile im Altsystem: samt Zuordnung zu Etappen anhängen.
            OfferImportStamps.Apply(freshLine, lineRows[legacyId].Stamp);
            context.Add(freshLine);
            context.Entry(freshLine).Property(LineCarrierIdProperty).CurrentValue = stored.Id;
            outcome.Notes.Count("Kalkulationszeilen nachgetragen");
            changes++;
        }

        foreach (var deleted in lines.Where(line => line.IsDeleted))
        {
            if (storedLines.TryGetValue(deleted.Id, out var line) && !line.IsDeleted)
            {
                OfferEntitySync.MarkDeleted(
                    context.Entry(line),
                    deleted.Stamp.UpdatedAt is { } updatedAt ? OfferImportStamps.ToOffset(updatedAt) : session.StartedAt,
                    OfferImportStamps.ModifiedBy(deleted.Stamp));
                outcome.Notes.Count("Kalkulationszeilen als gelöscht gekennzeichnet");
                changes++;
            }
        }

        return changes;
    }

    private static void MarkDeletedIfUntouched(Session session, LegacyOfferCarrierRow row, OfferCarrier? stored, Outcome outcome)
    {
        if (stored is null || stored.IsDeleted)
        {
            return;
        }

        if (!OfferImportStamps.IsUntouchedSinceImport(stored.ModifiedBy) || stored.Totals.Revision != 0)
        {
            outcome.Notes.Add("Verkehrsträger im Altsystem gelöscht, im neuen System geändert; nicht gelöscht", CarrierKey, row.Id);
            return;
        }

        stored.MarkDeleted(
            row.Stamp.UpdatedAt is { } updatedAt ? OfferImportStamps.ToOffset(updatedAt) : session.StartedAt,
            OfferImportStamps.ModifiedBy(row.Stamp));
        outcome.MarkedDeleted++;
    }

    // ---- Abbildung ----------------------------------------------------------------------------

    /// <summary>Bildet Verkehrsträger und Kalkulation aus den Altdaten (<see cref="OfferCarrier.FromLegacy"/>).</summary>
    private static OfferCarrier Build(
        Session session,
        OfferTarget offer,
        LegacyOfferCarrierRow row,
        List<LegacyOfferCalculationRow> lines,
        BlockState state,
        OfferImportNotes notes)
    {
        string Text(string? value, int maxLength, string column, string key, int id)
        {
            var result = OfferLegacyMapping.FitLine(value, maxLength, out var shortened);
            if (shortened)
            {
                notes.Add($"{column}: länger als {maxLength} Zeichen; gekürzt", key, id);
            }

            return result;
        }

        int Count(int value, string column)
        {
            if (value >= 0)
            {
                return value;
            }

            notes.Add($"{column}: negativ; als 0 übernommen", CarrierKey, row.Id);
            return 0;
        }

        Guid? shippingAddress = null;
        if (row.ShippingAddressLegacyId > 0)
        {
            if (state.Parties.Addresses.TryGetValue(row.ShippingAddressLegacyId, out var address))
            {
                shippingAddress = address.Id;
            }
            else
            {
                notes.Add("intShippingAddrID: Reederei gibt es im neuen System nicht; ohne Verweis übernommen", CarrierKey, row.Id, row.ShippingAddressLegacyId);
            }
        }

        Guid? shippingContact = null;
        if (row.ShippingContactLegacyId > 0)
        {
            if (state.Parties.Contacts.TryGetValue(row.ShippingContactLegacyId, out var contact))
            {
                shippingContact = contact;
            }
            else
            {
                notes.Add("intShippingAddrDID: Kontaktperson der Reederei gibt es im neuen System nicht; ohne Verweis übernommen", CarrierKey, row.Id, row.ShippingContactLegacyId);
            }
        }

        if (row.HasUnusedValues)
        {
            notes.Add("Preis VK, MwSt., ef. Menge, ef. Betrag oder Währung am Verkehrsträger mit Wert (ohne Feld, nicht übernommen)", CarrierKey, row.Id);
        }

        var data = new OfferCarrierData(
            Count(row.SortOrder, "intSort"),
            Count(row.CarrierTypeNumber, "intCarrierType"),
            Text(row.Description, OfferCalculationLimits.CarrierDescriptionMaxLength, "strDescription", CarrierKey, row.Id),
            shippingAddress,
            shippingContact,
            Text(row.Duration, OfferCalculationLimits.TextMaxLength, "strDuration", CarrierKey, row.Id),
            row.VolumeM3,
            row.VolumeCuft,
            row.WeightCuft,
            row.WeightKg,
            row.WeightLbs,
            Count(row.CollisCount, "intNoOfCollis"),
            OfferLegacyMapping.ToDate(row.PickupDate),
            OfferLegacyMapping.ToDate(row.DeliveryDate),
            OfferLegacyMapping.ToDate(row.PackingDate),
            Text(row.Airline, OfferCalculationLimits.TextMaxLength, "strAirline", CarrierKey, row.Id),
            Text(row.ShipName, OfferCalculationLimits.TextMaxLength, "strShipName", CarrierKey, row.Id),
            Text(row.Awb, OfferCalculationLimits.TextMaxLength, "strAWB", CarrierKey, row.Id),
            Text(row.BillOfLadingNo, OfferCalculationLimits.TextMaxLength, "strBLNo", CarrierKey, row.Id),
            Text(row.SealNo, OfferCalculationLimits.TextMaxLength, "strSealNo", CarrierKey, row.Id),
            Text(row.ContainerNo, OfferCalculationLimits.TextMaxLength, "strContainerNo", CarrierKey, row.Id),
            OfferLegacyMapping.ToDate(row.EtsDate),
            Text(row.EtsCity, OfferCalculationLimits.TextMaxLength, "strETSCity", CarrierKey, row.Id),
            OfferLegacyMapping.ToDate(row.EtaDate),
            Text(row.EtaCity, OfferCalculationLimits.TextMaxLength, "strETACity", CarrierKey, row.Id),
            Text(row.PortOfDeparture, OfferCalculationLimits.TextMaxLength, "strPortOfDeparture", CarrierKey, row.Id),
            Text(row.PortOfArrival, OfferCalculationLimits.TextMaxLength, "strPortOfArrival", CarrierKey, row.Id),
            Count(row.LiftvanCount, "intNoOfLiftvan"),
            Count(row.SkyboxCount, "intNoOfSkybox"),
            row.IsPrint,
            row.IsActive);

        var totals = OfferLegacyMapping.CarrierTotals(row, lines);
        if (totals.DiffersFromCarrier)
        {
            notes.Add("Summen am Verkehrsträger des Altsystems weichen von den Zeilen ab (F-13); aus den Zeilen übernommen", CarrierKey, row.Id);
        }

        if (totals.HasBothOverrides)
        {
            notes.Add("Zeile «Total» mit beiden Kennzeichen (Marge % und Marge CHF von Hand); «Marge %» übernommen", CarrierKey, row.Id);
        }

        var lineData = new List<OfferCalculationLineLegacyData>();
        foreach (var line in lines.Where(line => !line.IsDeleted).OrderBy(line => line.SortOrder).ThenBy(line => line.Id))
        {
            lineData.Add(MapLine(session, offer, line, state, notes, Text));
        }

        return OfferCarrier.FromLegacy(
            OfferCarrierId.New(),
            offer.Id,
            row.Id,
            data,
            row.IsApproved,
            totals.Totals,
            totals.OverrideKind,
            totals.OverrideValue,
            lineData);
    }

    private static OfferCalculationLineLegacyData MapLine(
        Session session,
        OfferTarget offer,
        LegacyOfferCalculationRow row,
        BlockState state,
        OfferImportNotes notes,
        Func<string?, int, string, string, int, string> text)
    {
        var master = session.Master;
        var kind = OfferLegacyMapping.LineKindOf(row.ProfitOrTotal);
        if (kind is null)
        {
            notes.Add("intProfitOrTotal mit unbekanntem Wert; als Kostenzeile übernommen", LineKey, row.Id);
        }

        Guid? agent = null;
        if (row.AgentCustomerLegacyId > 0)
        {
            if (state.Parties.Customers.TryGetValue(row.AgentCustomerLegacyId, out var customer))
            {
                agent = customer;
            }
            else
            {
                notes.Add("intCustomerID: Agent gibt es im neuen System nicht; ohne Verweis übernommen", LineKey, row.Id, row.AgentCustomerLegacyId);
            }
        }

        Guid? currency = null;
        if (row.CurrencyLegacyId > 0)
        {
            if (master.Currencies.TryGetValue(row.CurrencyLegacyId, out var target))
            {
                currency = target.IsBaseCurrency ? null : target.Id;
            }
            else
            {
                notes.Add("intCurrencyID: Währung gibt es im neuen System nicht; in Hauswährung übernommen", LineKey, row.Id, row.CurrencyLegacyId);
            }
        }

        Guid? vatCode = null;
        if (row.VatLegacyId > 0)
        {
            if (master.VatCodes.TryGetValue(row.VatLegacyId, out var code))
            {
                vatCode = code;
            }
            else
            {
                notes.Add("intVATID: MwSt.-Code gibt es im neuen System nicht; ohne Code übernommen", LineKey, row.Id, row.VatLegacyId);
            }
        }

        var costSource = QuotationCalculationPlan.CostSourceOf(row.IsServiceItem, row.IsSellItem);
        var lineKind = kind ?? CalculationLineKind.Cost;
        var stageIds = new List<OfferStageId>();
        var keys = OfferLegacyMapping.ParseStageKeys(row.Supplier);
        if (keys is null)
        {
            notes.Add("strSupplier lässt sich nicht als Liste von Etappen lesen; ohne Etappen übernommen", LineKey, row.Id);
        }
        else if (keys.Count > 0 && (lineKind != CalculationLineKind.Cost || costSource == CalculationCostSource.Manual))
        {
            notes.Add("strSupplier nennt Etappen, die Zeile holt ihren Betrag aber nicht aus Positionen; ohne Etappen übernommen", LineKey, row.Id);
        }
        else
        {
            foreach (var key in keys)
            {
                if (state.Stages.TryGetValue(key, out var stage) && stage.OfferId == offer.Id && !stage.IsDeleted)
                {
                    stageIds.Add(stage.Id);
                }
                else
                {
                    notes.Add("strSupplier nennt eine Etappe, die es in der Offerte nicht (mehr) gibt; ohne sie übernommen", LineKey, row.Id, key);
                }
            }
        }

        var data = new OfferCalculationLineData(
            text(row.Description, OfferCalculationLine.DescriptionMaxLength, "strDescription", LineKey, row.Id),
            agent,
            currency,
            row.Rate,
            text(row.CalcCode, OfferCalculationLine.CalcCodeMaxLength, "strCalc", LineKey, row.Id),
            row.Quantity,
            row.PriceForeign,
            row.AmountForeign,
            row.Price,
            row.Amount,
            row.ProfitPercent,
            row.IsProfitPercentEdited,
            row.PriceSell,
            vatCode,
            row.QuantityActual,
            row.AmountActual,
            row.IsIncluded);

        return new OfferCalculationLineLegacyData(
            row.Id,
            lineKind,
            row.SortOrder,
            data,
            costSource,
            row.ProfitAmount,
            row.IsProfitAmountEdited,
            row.AmountSell,
            row.VatAmount,
            stageIds);
    }

    private static void Stamp(Session session, OfferCarrier carrier, LegacyOfferCarrierRow row, List<LegacyOfferCalculationRow> lines)
    {
        carrier.SetTenant(session.TenantId);
        OfferImportStamps.Apply(carrier, row.Stamp);
        var stamps = lines.ToDictionary(line => line.Id, line => line.Stamp);
        foreach (var line in carrier.AllLines)
        {
            OfferImportStamps.Apply(line, stamps[line.LegacyId!.Value]);
        }
    }

    private sealed record OfferTarget(int LegacyId, OfferId Id, bool IsDeleted, bool IsOrdered);

    private sealed record StageTarget(OfferStageId Id, OfferId OfferId, bool IsDeleted);

    private sealed record Bundle(OfferTarget Offer, List<LegacyOfferCarrierRow> Carriers, List<LegacyOfferCalculationRow> Lines);

    private sealed record BlockState(Dictionary<int, StageTarget> Stages, Dictionary<int, OfferCarrier> Carriers, OfferPartyLookups Parties);

    /// <summary>Was mit den Verkehrsträgern einer Offerte geschah; zählt erst nach dem Speichern.</summary>
    private sealed class Outcome
    {
        public OfferImportNotes Notes { get; } = new();

        public int Imported { get; set; }

        public int Refreshed { get; set; }

        public int MarkedDeleted { get; set; }

        public int Failed { get; set; }

        public int Skipped { get; set; }
    }

    private sealed class Session
    {
        public required IServiceProvider Services { get; init; }

        public required QuotationDbContext Context { get; init; }

        public required Guid TenantId { get; init; }

        public required bool DryRun { get; init; }

        public required OfferMasterData Master { get; init; }

        public required OfferImportReport Report { get; init; }

        public OfferImportNotes Notes { get; } = new();

        public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
    }
}
