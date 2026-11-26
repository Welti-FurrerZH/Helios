using System.Globalization;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.Quotation.Infrastructure.Persistence.Offers;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Offerten mit Etappen, Etappenadressen, Texten und Zählerständen (Befehl
/// <c>offers</c>; Entwurf Offerte, Abschnitt 7, Reihenfolge 1).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Gelesen werden aus dem Export-Ordner <c>tblQuotation.json</c>, <c>tblQuotationTask.json</c>,
/// <c>tblQuotationAddress.json</c>, <c>tblQuotationText.json</c>, <c>tblQuotationTaskText.json</c>
/// und, falls vorhanden, <c>xst_AutoId.json</c> (Abfragen unter <c>exports/offers.*.sql</c>); nie
/// eine Datenbank des Altsystems. Alle Dateien sind nach <c>intQuotationID</c> sortiert und werden
/// Zeile für Zeile gelesen; gespeichert wird in Blöcken von <see cref="BlockSize"/> Offerten.
/// </item>
/// <item>
/// Wiederholbar über den Schlüssel des Altsystems: Eine bereits übernommene Offerte wird nicht
/// noch einmal angelegt. Sie wird nachgeführt (Kopf, Texte, Etappen, Adressen), soweit die Zeilen
/// seit der Übernahme im neuen System unberührt sind (<see cref="OfferImportStamps.IsUntouchedSinceImport"/>);
/// so kommen auch Verweise dazu, die beim ersten Lauf fehlten. Eine im Altsystem gelöschte,
/// unberührte Offerte wird als gelöscht gekennzeichnet. Geänderte und umgewandelte Offerten bleiben
/// unberührt und stehen im Bericht.
/// </item>
/// <item>
/// Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden nicht übernommen, Offerten ohne Nummer werden
/// übergangen und gezählt. Doppelte Offertnummern: Die jüngste behält die Nummer, die übrigen
/// erhalten «{Nummer} (alt {intQuotationID})».
/// </item>
/// <item>
/// Verweise über den Schlüssel des Altsystems; 0 oder nicht auffindbar heisst leer, der alte
/// Schlüssel steht im Bericht. Ohne Bereich wird eine Offerte nicht übernommen (Pflichtfeld).
/// </item>
/// <item>
/// Texte: je Feld der Text in der Sprache der Offerte (Sprache der Kundenadresse, sonst Deutsch),
/// ersatzweise Deutsch, ersatzweise der erste nicht leere; gewandelt mit <see cref="Helios.Shared.Domain.Text.LegacyRtf"/>.
/// Interne Notizen und Bemerkungen der Etappenadressen werden reiner Text.
/// </item>
/// <item>Schalter <c>--from-year</c> und <c>--texts-from-year</c>: <see cref="OfferImportOptions"/>.</item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, nie Inhalte.</item>
/// </list>
/// </remarks>
public static class OfferImport
{
    public const string Command = "offers";

    public const string OfferFile = "tblQuotation.json";

    public const string StageFile = "tblQuotationTask.json";

    public const string AddressFile = "tblQuotationAddress.json";

    public const string TextFile = "tblQuotationText.json";

    public const string StageTextFile = "tblQuotationTaskText.json";

    public const string CounterFile = "xst_AutoId.json";

    /// <summary>Offerten je Speichervorgang.</summary>
    public const int BlockSize = 500;

    private const string Tables = "tblQuotation, tblQuotationTask, tblQuotationAddress, tblTextDetail, xst_AutoId";

    private const string OfferKey = "intQuotationID";

    private const string StageKey = "intQuotationTaskID";

    private const string AddressKey = "intQuotAddressID";

    /// <summary>Status «Offerte abgelehnt»: nur er trägt Ablehnungsgrund und -text.</summary>
    private const int DeclinedStatus = OfferStatus.Declined;

    /// <summary>Die sieben Textschlüssel und ihre Felder (<c>usp_QUOT_GetQuotation.sql:170-189</c>, Entwurf 3.2).</summary>
    private static readonly (int TextNo, string Field)[] TextFields =
    [
        (5, nameof(Offer.IntroText)),
        (1, nameof(Offer.OurServicesText)),
        (2, nameof(Offer.YourServicesText)),
        (3, nameof(Offer.SpecialText)),
        (4, nameof(Offer.RemarksText)),
        (6, nameof(Offer.ClosingText)),
        (7, nameof(Offer.FreightText)),
    ];

    /// <summary>Felder des Kopfs, die das Nachführen nie überschreibt (Nummer eigens; Nachfassen und Umwandlung gehören dem neuen System).</summary>
    private static readonly string[] HeadExcluded =
    [
        nameof(Offer.Number), nameof(Offer.FollowUpOfOfferId), nameof(Offer.FollowUpSequence), nameof(Offer.FollowedUpAt), nameof(Offer.OrderedAt),
    ];

    private static readonly string[] StageExcluded = [nameof(OfferStage.Number)];

    private enum OutcomeKind
    {
        Unchanged,
        Imported,
        Refreshed,
        MarkedDeleted,
        Failed,
    }

    /// <summary>Übernahme aller Offerten mit allen Texten.</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken) =>
        RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, OfferImportOptions.All, cancellationToken);

    /// <summary>Übernahme mit den Schaltern der Befehlszeile (<c>--from-year</c>, <c>--texts-from-year</c>).</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        OfferImportOptions options;
        try
        {
            options = OfferImportOptions.Parse(arguments);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return Task.FromResult(1);
        }

        return RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, options, cancellationToken);
    }

    /// <summary>Führt die Übernahme aus und gibt den Exit-Code zurück (0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen).</summary>
    public static async Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        OfferImportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        ArgumentNullException.ThrowIfNull(options);

        var report = new OfferImportReport
        {
            Command = Command,
            Tables = Tables,
            DryRun = dryRun,
            FromYear = options.FromYear,
            TextsFromYear = options.TextsFromYear,
        };

        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var directory = Path.GetFullPath(exportDirectory);
            foreach (var file in new[] { OfferFile, StageFile, AddressFile, TextFile, StageTextFile })
            {
                if (!File.Exists(Path.Combine(directory, file)))
                {
                    throw new InvalidDataException($"Die Datei '{Path.Combine(directory, file)}' fehlt.");
                }
            }

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
            var session = new Session
            {
                Services = services,
                Context = services.GetRequiredService<QuotationDbContext>(),
                TenantId = tenantId,
                LegacyCompanyId = await OfferImportRun.FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken),
                DryRun = dryRun,
                Options = options,
                Master = await OfferMasterData.LoadAsync(services, tenantId, cancellationToken),
                Report = report,
            };

            if (session.Master.Departments.Count == 0)
            {
                throw new InvalidDataException("Im neuen System gibt es keine übernommenen Bereiche. Zuerst den Befehl «departments» ausführen.");
            }

            await ImportOffersAsync(session, directory, cancellationToken);
            await ImportCountersAsync(session, directory, cancellationToken);
            session.Notes.WriteTo(report);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch: Datei fehlt, ist unlesbar oder nicht sortiert. Bereits gespeicherte Blöcke
            // bleiben; ein neuer Lauf erkennt sie am Schlüssel des Altsystems.
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return 1;
        }

        return await OfferImportRun.FinishAsync(report, reportPath, cancellationToken);
    }

    // ---- Ablauf -----------------------------------------------------------------------------

    private static async Task ImportOffersAsync(Session session, string directory, CancellationToken cancellationToken)
    {
        var report = session.Report;
        var context = session.Context;

        // Durchgang 1: nur Schlüssel und Nummern, um doppelte Nummern zu erkennen.
        var numberRows = new List<LegacyOfferNumberRow>();
        await using (var rows = OfferJsonRows<LegacyOfferNumberRow>.Open(Path.Combine(directory, OfferFile), LegacyOfferNumberRow.Parse, cancellationToken))
        {
            while (await rows.NextAsync() is { } row)
            {
                numberRows.Add(row);
            }
        }

        var duplicates = numberRows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).Order().Take(20).ToList();
        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"{OfferFile} enthält intQuotationID mehrfach: {JoinIds(duplicates)}.");
        }

        var companies = numberRows.Select(row => row.CompanyId).Distinct().Order().ToList();
        if (companies.Count > 1)
        {
            report.Issues.Add(
                $"Der Export enthält Offerten mehrerer Firmen des Altsystems (intCompanyID: {JoinIds(companies)}). " +
                $"Übernommen wird nur intCompanyID {session.LegacyCompanyId}.");
        }

        session.PlannedNumbers = OfferLegacyMapping.PlanNumbers(numberRows, session.LegacyCompanyId);
        numberRows.Clear();

        // Was es im neuen System schon gibt: übernommene Offerten und vergebene Nummern.
        session.Imported = (await context.Set<Offer>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(offer => offer.TenantId == session.TenantId && offer.LegacyId != null)
                .Select(offer => offer.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var numbers = await context.Set<Offer>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(offer => offer.TenantId == session.TenantId && !offer.IsDeleted)
            .Select(offer => new { offer.Number, offer.LegacyId })
            .ToListAsync(cancellationToken);
        foreach (var entry in numbers)
        {
            session.TakenNumbers.TryAdd(entry.Number, entry.LegacyId ?? 0);
        }

        // Durchgang 2: alle Dateien nebeneinander, Offerte für Offerte.
        await using var offerRows = OfferJsonRows<LegacyOfferRow>.Open(Path.Combine(directory, OfferFile), LegacyOfferRow.Parse, cancellationToken);
        await using var stageRows = OfferJsonRows<LegacyOfferStageRow>.Open(Path.Combine(directory, StageFile), LegacyOfferStageRow.Parse, cancellationToken);
        await using var addressRows = OfferJsonRows<LegacyOfferAddressRow>.Open(Path.Combine(directory, AddressFile), LegacyOfferAddressRow.Parse, cancellationToken);
        await using var textRows = OfferJsonRows<LegacyOfferTextRow>.Open(Path.Combine(directory, TextFile), LegacyOfferTextRow.Parse, cancellationToken);
        await using var stageTextRows = OfferJsonRows<LegacyOfferStageTextRow>.Open(Path.Combine(directory, StageTextFile), LegacyOfferStageTextRow.Parse, cancellationToken);
        var stages = new OfferSortedGroups<LegacyOfferStageRow>(stageRows, row => row.OfferLegacyId, OfferKey);
        var addresses = new OfferSortedGroups<LegacyOfferAddressRow>(addressRows, row => row.OfferLegacyId, OfferKey);
        var texts = new OfferSortedGroups<LegacyOfferTextRow>(textRows, row => row.OfferLegacyId, OfferKey);
        var stageTexts = new OfferSortedGroups<LegacyOfferStageTextRow>(stageTextRows, row => row.OfferLegacyId, OfferKey);

        var block = new List<Bundle>(BlockSize);
        var lastId = int.MinValue;
        while (await offerRows.NextAsync() is { } row)
        {
            if (row.Id <= lastId)
            {
                throw new InvalidDataException($"{OfferFile} ist nicht nach intQuotationID sortiert (Zeile {offerRows.RowNumber}).");
            }

            lastId = row.Id;
            report.SourceRows++;

            if (row.CompanyId != session.LegacyCompanyId)
            {
                report.Skipped++;
                session.Notes.Count("Offerten anderer Firmen des Altsystems (übergangen)");
                continue;
            }

            var imported = session.Imported.Contains(row.Id);
            if (row.IsDeleted && !imported)
            {
                report.Skipped++;
                session.Notes.Count("Offerten im Altsystem gelöscht (nicht übernommen)");
                continue;
            }

            var offerDate = OfferLegacyMapping.ToDate(row.OfferDate) ?? OfferLegacyMapping.ToDate(row.Stamp.CreatedAt);
            if (offerDate is { } date && !session.Options.Includes(date))
            {
                report.Skipped++;
                session.Notes.Count("Offerten vor dem Stichjahr --from-year (übergangen)");
                continue;
            }

            if (!imported && !session.PlannedNumbers.ContainsKey(row.Id))
            {
                report.Skipped++;
                session.Notes.Add("Offerte ohne Offertnummer (strQuotationNo leer); übergangen", OfferKey, row.Id);
                continue;
            }

            var withTexts = offerDate is not { } textDate || session.Options.TakesTexts(textDate);
            if (!withTexts)
            {
                session.Notes.Count("Offerten vor dem Stichjahr --texts-from-year (ohne Texte)");
            }

            block.Add(row.IsDeleted
                ? new Bundle(row, offerDate, [], [], [], [], WithTexts: false)
                : new Bundle(
                    row,
                    offerDate,
                    await stages.TakeAsync(row.Id),
                    await addresses.TakeAsync(row.Id),
                    withTexts ? await texts.TakeAsync(row.Id) : [],
                    await stageTexts.TakeAsync(row.Id),
                    withTexts));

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

        await stages.DrainAsync();
        await addresses.DrainAsync();
        await texts.DrainAsync();
        await stageTexts.DrainAsync();
        session.Notes.Count("tblQuotationTask: Zeilen gelesen", stages.ReadRows);
        session.Notes.Count("tblQuotationTask: Zeilen ohne bearbeitete Offerte (übergangen)", stages.SkippedRows);
        session.Notes.Count("tblQuotationAddress: Zeilen gelesen", addresses.ReadRows);
        session.Notes.Count("tblQuotationAddress: Zeilen ohne bearbeitete Offerte (übergangen)", addresses.SkippedRows);
        session.Notes.Count("tblQuotationText: Zeilen gelesen", texts.ReadRows);
        session.Notes.Count("tblQuotationText: Zeilen ohne bearbeitete Offerte oder vor --texts-from-year (übergangen)", texts.SkippedRows);
        session.Notes.Count("tblQuotationTaskText: Zeilen gelesen", stageTexts.ReadRows);
        session.Notes.Count("tblQuotationTaskText: Zeilen ohne bearbeitete Offerte (übergangen)", stageTexts.SkippedRows);
    }

    /// <summary>
    /// Bearbeitet einen Block und speichert ihn. Scheitert das Speichern, wird jede Offerte des
    /// Blocks für sich wiederholt; so bleibt ein Fehler bei der Offerte, die ihn verursacht.
    /// </summary>
    private static async Task ProcessBlockAsync(Session session, List<Bundle> block, CancellationToken cancellationToken)
    {
        var context = session.Context;
        var lookups = await LoadPartiesAsync(session, block, cancellationToken);
        var existing = await LoadExistingAsync(session, block.Select(bundle => bundle.Row.Id).Where(session.Imported.Contains).ToList(), cancellationToken);

        var outcomes = new List<Outcome>(block.Count);
        foreach (var bundle in block)
        {
            outcomes.Add(Apply(session, bundle, existing.GetValueOrDefault(bundle.Row.Id), lookups));
        }

        if (!session.DryRun && context.ChangeTracker.HasChanges())
        {
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is DbUpdateException or ConcurrencyConflictException)
            {
                context.ChangeTracker.Clear();
                foreach (var outcome in outcomes)
                {
                    Release(session, outcome);
                }

                foreach (var bundle in block)
                {
                    await RetryAloneAsync(session, bundle, lookups, cancellationToken);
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

    private static async Task RetryAloneAsync(Session session, Bundle bundle, OfferPartyLookups lookups, CancellationToken cancellationToken)
    {
        var context = session.Context;
        var existing = session.Imported.Contains(bundle.Row.Id)
            ? await LoadExistingAsync(session, [bundle.Row.Id], cancellationToken)
            : new Dictionary<int, ExistingOffer>();
        var outcome = Apply(session, bundle, existing.GetValueOrDefault(bundle.Row.Id), lookups);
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
            Release(session, outcome);
            session.Report.Failed++;
            session.Notes.Add($"Speichern gescheitert ({OfferImportRun.SaveFailureReason(exception)}); nicht übernommen bzw. nicht nachgeführt", OfferKey, bundle.Row.Id);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    /// <summary>Zählt die Feststellungen einer gespeicherten (bzw. im Probelauf geprüften) Offerte.</summary>
    private static void Commit(Session session, Outcome outcome)
    {
        session.Notes.Merge(outcome.Notes);
        var report = session.Report;
        switch (outcome.Kind)
        {
            case OutcomeKind.Imported:
                report.Imported++;
                session.Imported.Add(outcome.LegacyId);
                break;
            case OutcomeKind.Refreshed:
                report.Refreshed++;
                break;
            case OutcomeKind.MarkedDeleted:
                report.MarkedDeleted++;
                break;
            case OutcomeKind.Failed:
                report.Failed++;
                break;
            default:
                report.Unchanged++;
                break;
        }
    }

    /// <summary>Gibt die Nummern frei, die eine nicht gespeicherte Offerte belegt hätte.</summary>
    private static void Release(Session session, Outcome outcome)
    {
        foreach (var number in outcome.ReservedNumbers)
        {
            if (session.TakenNumbers.TryGetValue(number, out var owner) && owner == outcome.LegacyId)
            {
                session.TakenNumbers.Remove(number);
            }
        }

        outcome.ReservedNumbers.Clear();
    }

    private static async Task<OfferPartyLookups> LoadPartiesAsync(Session session, List<Bundle> block, CancellationToken cancellationToken)
    {
        var rows = block.Where(bundle => !bundle.Row.IsDeleted).Select(bundle => bundle.Row).ToList();
        var addressIds = rows.SelectMany(row => new[]
        {
            row.AddressLegacyId, row.InvoiceAddressLegacyId, row.BookingAgentAddressLegacyId, row.OriginAgentAddressLegacyId,
            row.DestinationAgentAddressLegacyId, row.CleaningCompanyAddressLegacyId,
        });
        var contactIds = rows.SelectMany(row => new[]
        {
            row.ContactLegacyId, row.InvoiceContactLegacyId, row.BookingAgentContactLegacyId, row.OriginAgentContactLegacyId,
            row.DestinationAgentContactLegacyId,
        });
        return await OfferPartyLookups.LoadAsync(
            session.Services, session.TenantId, addressIds, contactIds, rows.Select(row => row.CustomerLegacyId), cancellationToken);
    }

    /// <summary>Bereits übernommene Offerten des Blocks, verfolgt, mit allen Etappen und Adressen (auch gelöschten).</summary>
    private static async Task<Dictionary<int, ExistingOffer>> LoadExistingAsync(Session session, List<int> legacyIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, ExistingOffer>();
        if (legacyIds.Count == 0)
        {
            return result;
        }

        var offers = await session.Context.Set<Offer>()
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(offer => offer.TenantId == session.TenantId && offer.LegacyId != null && legacyIds.Contains(offer.LegacyId!.Value))
            .Include(offer => offer.Stages)
            .ThenInclude(stage => stage.Addresses)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        var stagesByOffer = session.Context.Set<OfferStage>().Local
            .GroupBy(stage => stage.OfferId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var addressesByStage = session.Context.Set<OfferStageAddress>().Local
            .GroupBy(address => address.StageId)
            .ToDictionary(group => group.Key, group => group.ToList());

        foreach (var offer in offers)
        {
            var offerStages = stagesByOffer.GetValueOrDefault(offer.Id) ?? [];
            var offerAddresses = offerStages.SelectMany(stage => addressesByStage.GetValueOrDefault(stage.Id) ?? []).ToList();
            result[offer.LegacyId!.Value] = new ExistingOffer(offer, offerStages, offerAddresses);
        }

        return result;
    }

    // ---- Eine Offerte -----------------------------------------------------------------------

    private static Outcome Apply(Session session, Bundle bundle, ExistingOffer? existing, OfferPartyLookups lookups)
    {
        var outcome = new Outcome(bundle.Row.Id);
        try
        {
            if (existing is null)
            {
                ApplyNew(session, bundle, lookups, outcome);
            }
            else
            {
                ApplyExisting(session, bundle, existing, lookups, outcome);
            }
        }
        catch (DomainException exception)
        {
            // Die Domäne lehnt die Altdaten ab (z. B. ein Text, der trotz Kürzung zu lang ist).
            // Gebaut wird vor jeder Änderung am Kontext; die Offerte bleibt unverändert.
            Release(session, outcome);
            outcome.Kind = existing is null ? OutcomeKind.Failed : OutcomeKind.Unchanged;
            outcome.Notes.Add(
                existing is null ? $"Von der Domäne abgelehnt ({exception.Message}); nicht übernommen" : $"Von der Domäne abgelehnt ({exception.Message}); nicht nachgeführt",
                OfferKey,
                bundle.Row.Id);
        }

        return outcome;
    }

    private static void ApplyNew(Session session, Bundle bundle, OfferPartyLookups lookups, Outcome outcome)
    {
        var row = bundle.Row;
        var data = Map(session, bundle, lookups, outcome.Notes);
        if (data is null)
        {
            outcome.Kind = OutcomeKind.Failed;
            return;
        }

        var planned = session.PlannedNumbers[row.Id];
        if (!string.Equals(planned, (row.Number ?? string.Empty).Trim(), StringComparison.Ordinal))
        {
            outcome.Notes.Add("Doppelte Offertnummer: eine jüngere Offerte trägt sie; übernommen als «Nummer (alt intQuotationID)»", OfferKey, row.Id);
        }

        var number = Reserve(session, row.Id, planned, outcome);
        var offer = Offer.FromLegacy(data with { Number = number });
        offer.SetTenant(session.TenantId);
        OfferImportStamps.Apply(offer, row.Stamp);

        var stageRows = bundle.Stages.ToDictionary(stage => stage.Id);
        var addressRows = bundle.Addresses.ToDictionary(address => address.Id);
        foreach (var stage in offer.Stages)
        {
            StampStage(session, stage, stageRows[stage.LegacyId!.Value]);
            foreach (var address in stage.Addresses)
            {
                StampAddress(session, address, addressRows[address.LegacyId!.Value]);
            }

            outcome.Notes.Count("Etappen übernommen");
            outcome.Notes.Count("Etappenadressen übernommen", stage.Addresses.Count);
        }

        session.Context.Set<Offer>().Add(offer);
        outcome.Kind = OutcomeKind.Imported;
    }

    private static void ApplyExisting(Session session, Bundle bundle, ExistingOffer existing, OfferPartyLookups lookups, Outcome outcome)
    {
        var row = bundle.Row;
        var offer = existing.Offer;
        var context = session.Context;
        var untouched = OfferImportStamps.IsUntouchedSinceImport(offer.ModifiedBy);

        if (offer.IsDeleted)
        {
            if (!row.IsDeleted)
            {
                outcome.Notes.Add("Im neuen System gelöscht; nicht nachgeführt", OfferKey, row.Id);
            }

            return;
        }

        if (offer.OrderedAt is not null)
        {
            outcome.Notes.Add("In einen Auftrag umgewandelt und deshalb schreibgeschützt; nicht nachgeführt", OfferKey, row.Id);
            return;
        }

        if (row.IsDeleted)
        {
            if (untouched)
            {
                offer.MarkDeleted(DeletedAt(session, row.Stamp), OfferImportStamps.ModifiedBy(row.Stamp));
                outcome.Kind = OutcomeKind.MarkedDeleted;
            }
            else
            {
                outcome.Notes.Add("Im Altsystem gelöscht, im neuen System seit der Übernahme geändert; nicht gelöscht", OfferKey, row.Id);
            }

            return;
        }

        var data = Map(session, bundle, lookups, outcome.Notes);
        if (data is null)
        {
            outcome.Notes.Add("Nicht nachgeführt, weil die Altdaten nicht mehr übernommen werden könnten", OfferKey, row.Id);
            return;
        }

        var fresh = Offer.FromLegacy(data with { Number = offer.Number });
        var changes = 0;
        var offerEntry = context.Entry(offer);
        if (untouched)
        {
            changes += OfferEntitySync.CopyValues(offerEntry, fresh, HeadExcluded);
            if (session.PlannedNumbers.TryGetValue(row.Id, out var planned) && !string.Equals(planned, offer.Number, StringComparison.Ordinal))
            {
                if (IsFree(session, planned, row.Id))
                {
                    Reserve(session, row.Id, planned, outcome);
                    offerEntry.Property(entry => entry.Number).CurrentValue = planned;
                    changes++;
                    outcome.Notes.Add("Offertnummer im Altsystem geändert; nachgeführt", OfferKey, row.Id);
                }
                else
                {
                    outcome.Notes.Add("Offertnummer im Altsystem geändert, die neue Nummer ist vergeben; alte Nummer belassen", OfferKey, row.Id);
                }
            }
        }
        else if (OfferEntitySync.CopyValues(offerEntry, fresh, HeadExcluded, apply: false) > 0)
        {
            outcome.Notes.Add("Kopf im neuen System seit der Übernahme geändert; nicht nachgeführt", OfferKey, row.Id);
        }

        changes += SyncStages(session, bundle, existing, fresh, outcome);
        outcome.Kind = changes > 0 ? OutcomeKind.Refreshed : OutcomeKind.Unchanged;
    }

    /// <summary>Führt Etappen und Adressen einer bereits übernommenen Offerte nach; jede Zeile für sich.</summary>
    private static int SyncStages(Session session, Bundle bundle, ExistingOffer existing, Offer fresh, Outcome outcome)
    {
        var context = session.Context;
        var changes = 0;
        var stageRows = bundle.Stages.ToDictionary(stage => stage.Id);
        var addressRows = bundle.Addresses.ToDictionary(address => address.Id);
        var storedStages = existing.Stages.Where(stage => stage.LegacyId is not null).GroupBy(stage => stage.LegacyId!.Value).ToDictionary(group => group.Key, group => group.First());
        var storedAddresses = existing.Addresses.Where(address => address.LegacyId is not null).GroupBy(address => address.LegacyId!.Value).ToDictionary(group => group.Key, group => group.First());

        // Nummern, die eine Etappe nachgeführt erhalten darf: weder vorher noch jetzt vergeben.
        var originalNumbers = existing.Stages.Where(stage => !stage.IsDeleted).Select(stage => stage.Number).ToHashSet();
        var activeNumbers = new HashSet<int>(originalNumbers);

        foreach (var freshStage in fresh.Stages.OrderBy(stage => stage.LegacyId))
        {
            var legacyId = freshStage.LegacyId!.Value;
            if (storedStages.TryGetValue(legacyId, out var stage))
            {
                if (stage.IsDeleted)
                {
                    outcome.Notes.Add("Etappe im neuen System gelöscht; nicht nachgeführt", StageKey, legacyId);
                    continue;
                }

                var stageEntry = context.Entry(stage);
                if (OfferImportStamps.IsUntouchedSinceImport(stage.ModifiedBy))
                {
                    changes += OfferEntitySync.CopyValues(stageEntry, freshStage, StageExcluded);
                    if (freshStage.Number != stage.Number && !originalNumbers.Contains(freshStage.Number) && activeNumbers.Add(freshStage.Number))
                    {
                        stageEntry.Property(entry => entry.Number).CurrentValue = freshStage.Number;
                        changes++;
                    }
                }
                else if (OfferEntitySync.CopyValues(stageEntry, freshStage, StageExcluded, apply: false) > 0)
                {
                    outcome.Notes.Add("Etappe im neuen System seit der Übernahme geändert; nicht nachgeführt", StageKey, legacyId);
                }

                changes += SyncAddresses(session, stage, freshStage, storedAddresses, addressRows, outcome);
                continue;
            }

            // Neue Etappe im Altsystem: mit ihren Adressen anhängen.
            var number = freshStage.Number;
            if (!activeNumbers.Add(number))
            {
                number = activeNumbers.Max() + 1;
                activeNumbers.Add(number);
                outcome.Notes.Add("Nachgetragene Etappe: Nummer schon vergeben; nächste freie Nummer erhalten", StageKey, legacyId);
            }

            // Erst verfolgen, dann an die gespeicherte Offerte hängen (Fremdschlüssel und Nummer).
            StampStage(session, freshStage, stageRows[legacyId]);
            var newEntry = context.Entry(freshStage);
            newEntry.State = EntityState.Added;
            newEntry.Property(entry => entry.OfferId).CurrentValue = existing.Offer.Id;
            newEntry.Property(entry => entry.Number).CurrentValue = number;
            foreach (var address in freshStage.Addresses)
            {
                StampAddress(session, address, addressRows[address.LegacyId!.Value]);
                context.Entry(address).State = EntityState.Added;
            }

            outcome.Notes.Count("Etappen nachgetragen");
            outcome.Notes.Count("Etappenadressen nachgetragen", freshStage.Addresses.Count);
            changes++;
        }

        // Im Altsystem gelöschte Etappen: unberührt im neuen System als gelöscht kennzeichnen.
        foreach (var deleted in bundle.Stages.Where(stage => stage.IsDeleted))
        {
            if (!storedStages.TryGetValue(deleted.Id, out var stage) || stage.IsDeleted)
            {
                continue;
            }

            if (!OfferImportStamps.IsUntouchedSinceImport(stage.ModifiedBy))
            {
                outcome.Notes.Add("Etappe im Altsystem gelöscht, im neuen System geändert; nicht gelöscht", StageKey, deleted.Id);
                continue;
            }

            var deletedAt = DeletedAt(session, deleted.Stamp);
            var deletedBy = OfferImportStamps.ModifiedBy(deleted.Stamp);
            OfferEntitySync.MarkDeleted(context.Entry(stage), deletedAt, deletedBy);
            foreach (var address in existing.Addresses.Where(address => address.StageId == stage.Id && !address.IsDeleted))
            {
                OfferEntitySync.MarkDeleted(context.Entry(address), deletedAt, deletedBy);
            }

            outcome.Notes.Count("Etappen als gelöscht gekennzeichnet");
            changes++;
        }

        return changes;
    }

    private static int SyncAddresses(
        Session session,
        OfferStage stage,
        OfferStage freshStage,
        Dictionary<int, OfferStageAddress> storedAddresses,
        Dictionary<int, LegacyOfferAddressRow> addressRows,
        Outcome outcome)
    {
        var context = session.Context;
        var changes = 0;
        foreach (var freshAddress in freshStage.Addresses)
        {
            var legacyId = freshAddress.LegacyId!.Value;
            if (storedAddresses.TryGetValue(legacyId, out var address))
            {
                if (address.IsDeleted)
                {
                    outcome.Notes.Add("Etappenadresse im neuen System gelöscht; nicht nachgeführt", AddressKey, legacyId);
                }
                else if (OfferImportStamps.IsUntouchedSinceImport(address.ModifiedBy))
                {
                    changes += OfferEntitySync.CopyValues(context.Entry(address), freshAddress);
                }
                else if (OfferEntitySync.CopyValues(context.Entry(address), freshAddress, apply: false) > 0)
                {
                    outcome.Notes.Add("Etappenadresse im neuen System seit der Übernahme geändert; nicht nachgeführt", AddressKey, legacyId);
                }

                continue;
            }

            StampAddress(session, freshAddress, addressRows[legacyId]);
            var entry = context.Entry(freshAddress);
            entry.State = EntityState.Added;
            entry.Property(value => value.StageId).CurrentValue = stage.Id;
            outcome.Notes.Count("Etappenadressen nachgetragen");
            changes++;
        }

        foreach (var deleted in addressRows.Values.Where(row => row.IsDeleted && row.StageLegacyId == stage.LegacyId))
        {
            if (storedAddresses.TryGetValue(deleted.Id, out var address)
                && !address.IsDeleted
                && OfferImportStamps.IsUntouchedSinceImport(address.ModifiedBy))
            {
                OfferEntitySync.MarkDeleted(context.Entry(address), DeletedAt(session, deleted.Stamp), OfferImportStamps.ModifiedBy(deleted.Stamp));
                outcome.Notes.Count("Etappenadressen als gelöscht gekennzeichnet");
                changes++;
            }
        }

        return changes;
    }

    // ---- Abbildung ----------------------------------------------------------------------------

    /// <summary>
    /// Bildet die Altdaten einer Offerte auf <see cref="OfferLegacyData"/> ab; <c>null</c>, wenn sie
    /// nicht übernommen werden kann (Bereich oder Datum fehlt). Die Feststellungen gehen in
    /// <paramref name="notes"/>.
    /// </summary>
    private static OfferLegacyData? Map(Session session, Bundle bundle, OfferPartyLookups lookups, OfferImportNotes notes)
    {
        var row = bundle.Row;
        var id = row.Id;
        var master = session.Master;

        Guid? Find(int legacyKey, IReadOnlyDictionary<int, Guid> map, string column, string label)
        {
            if (legacyKey <= 0)
            {
                return null;
            }

            if (map.TryGetValue(legacyKey, out var target))
            {
                return target;
            }

            notes.Add($"{column}: {label} gibt es im neuen System nicht; ohne diesen Verweis übernommen", OfferKey, id, legacyKey);
            return null;
        }

        Guid? FindAddress(int legacyKey, string column, string label)
        {
            if (legacyKey <= 0)
            {
                return null;
            }

            if (lookups.Addresses.TryGetValue(legacyKey, out var target))
            {
                return target.Id;
            }

            notes.Add($"{column}: {label} gibt es im neuen System nicht; ohne diesen Verweis übernommen", OfferKey, id, legacyKey);
            return null;
        }

        string Line(string? value, int maxLength, string column)
        {
            var result = OfferLegacyMapping.FitLine(value, maxLength, out var shortened);
            if (shortened)
            {
                notes.Add($"{column}: länger als {maxLength} Zeichen; gekürzt", OfferKey, id);
            }

            return result;
        }

        string Plain(string? value, int maxLength, string column)
        {
            var plain = OfferLegacyMapping.ToPlain(value, out var wasRtf);
            if (wasRtf)
            {
                notes.Add($"{column}: formatierter Text (RTF); als reiner Text übernommen", OfferKey, id);
            }

            var result = OfferLegacyMapping.FitPlain(plain, maxLength, out var shortened);
            if (shortened)
            {
                notes.Add($"{column}: länger als {maxLength} Zeichen; gekürzt", OfferKey, id);
            }

            return result;
        }

        int TypeNumber(int value, string column)
        {
            if (value >= 0)
            {
                return value;
            }

            notes.Add($"{column}: negativer Typwert; leer übernommen", OfferKey, id);
            return 0;
        }

        // Pflicht: Bereich und Datum.
        if (row.DepartmentLegacyId <= 0 || !master.Departments.TryGetValue(row.DepartmentLegacyId, out var departmentId))
        {
            notes.Add("intCompDepID: ohne Bereich oder Bereich nicht übernommen (zuerst «departments»); nicht übernommen", OfferKey, id, row.DepartmentLegacyId > 0 ? row.DepartmentLegacyId : null);
            return null;
        }

        if (bundle.OfferDate is not { } offerDate)
        {
            notes.Add("dtmQuotationDate und dtmCreatedDate leer; nicht übernommen", OfferKey, id);
            return null;
        }

        if (OfferLegacyMapping.ToDate(row.OfferDate) is null)
        {
            notes.Add("dtmQuotationDate leer; Erstelldatum als Offertdatum übernommen", OfferKey, id);
        }

        // Sprache der Offerte: Sprache der Kundenadresse, sonst Deutsch.
        var language = row.AddressLegacyId > 0 && lookups.Addresses.TryGetValue(row.AddressLegacyId, out var customerAddress)
            ? Offer.NormalizeLanguage(customerAddress.Language) ?? Offer.DefaultLanguage
            : Offer.DefaultLanguage;
        notes.Count("Sprache der Offerte " + language);

        // Status und Ablehnung.
        var status = row.StatusNumber;
        var isDeclined = status == DeclinedStatus;
        if (!isDeclined && (row.DeclineReasonNumber > 0 || !string.IsNullOrWhiteSpace(row.DeclineText)))
        {
            notes.Add("Ablehnungsgrund oder -text ohne Status 11 (abgelehnt); nicht übernommen", OfferKey, id);
        }

        var declineReason = isDeclined && row.DeclineReasonNumber > 0 ? row.DeclineReasonNumber : (int?)null;
        var declineText = isDeclined ? Line(row.DeclineText, Offer.DeclineTextMaxLength, "strNotAcceptText") : null;

        var edition = row.EditionNumber is { } version && version >= 1 ? version : 1;
        if (row.EditionNumber != 1)
        {
            notes.Add(row.EditionNumber is >= 1 ? "intVersion ungleich 1" : "intVersion leer oder kleiner als 1; als 1 übernommen", OfferKey, id);
        }

        // Texte.
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var multipleLanguages = false;
        foreach (var (textNo, field) in TextFields)
        {
            if (!bundle.WithTexts)
            {
                texts[field] = string.Empty;
                continue;
            }

            var converted = OfferLegacyMapping.ConvertRich(
                bundle.Texts.Where(text => text.TextNo == textNo).Select(Candidate),
                language,
                Offer.RichTextMaxLength);
            texts[field] = converted.Value;
            multipleLanguages |= converted.LanguageCount > 1;
            if (converted.Value.Length > 0)
            {
                notes.Count("Textfelder mit Text");
                if (converted.WasRtf)
                {
                    notes.Count("Textfelder aus RTF gewandelt");
                }

                if (!string.Equals(converted.Language, language, StringComparison.Ordinal))
                {
                    notes.Add("Text nicht in der Sprache der Offerte vorhanden; Ersatzsprache übernommen", OfferKey, id);
                }
            }

            if (converted.Lost.Count > 0)
            {
                notes.FormattingLost.Add(new OfferFormattingLoss(id, null, field, converted.Language, converted.Lost));
            }
        }

        if (multipleLanguages)
        {
            notes.Add("Texte in mehreren Sprachen; je Feld eine Sprache übernommen", OfferKey, id);
        }

        // Preisrechnung: Währung, Kurs, Pauschal, Gesamtrabatt.
        Guid? currencyId = null;
        var rate = 1m;
        if (row.CurrencyLegacyId > 0)
        {
            if (!master.Currencies.TryGetValue(row.CurrencyLegacyId, out var currency))
            {
                notes.Add("intCurrencyID: Währung gibt es im neuen System nicht; in Hauswährung übernommen", OfferKey, id, row.CurrencyLegacyId);
            }
            else if (!currency.IsBaseCurrency)
            {
                currencyId = currency.Id;
                if (OfferLegacyMapping.RateFromAmounts(row.NetFlatRate, row.NetFlatRateForeign) is { } ratio)
                {
                    rate = ratio;
                    notes.Count("Kurs aus decNetFlatRate / decNetFlatRateFC");
                }
                else if (OfferLegacyMapping.ValidRate(currency.Definition.RateOn(offerDate)) is { } dated)
                {
                    rate = dated;
                    notes.Count("Kurs der Währung am Offertdatum");
                }
                else
                {
                    notes.Add("Fremdwährung ohne Kurs (weder aus den Beträgen noch am Offertdatum); Kurs 1 übernommen", OfferKey, id, row.CurrencyLegacyId);
                }
            }
        }

        var discount = OfferLegacyMapping.ClampPercent(row.DiscountPercent, out var clamped);
        if (clamped)
        {
            notes.Add("decDiscount ausserhalb 0 bis 100 oder mit mehr als zwei Stellen; begrenzt übernommen", OfferKey, id);
        }

        if (row.IsFlatRate)
        {
            notes.Add("Pauschal (IsFlatRate = 1)", OfferKey, id);
        }

        CountUnused(row, notes);

        var data = new OfferData
        {
            EditionNumber = edition,
            Title = Line(row.Title, Offer.TitleMaxLength, "strQuotationTitle"),
            StatusNumber = status,
            DeclineReasonNumber = declineReason,
            DeclineText = declineText,
            OfferDate = offerDate,
            FirstContactDate = OfferLegacyMapping.ToDate(row.FirstContactDate),
            IsSurveyRequired = row.IsVisitRequired,
            SurveyDate = OfferLegacyMapping.ToDate(row.SurveyDate),
            DepartmentId = departmentId,
            BranchId = Find(row.BranchLegacyId, master.Branches, "intCompDepBraID", "die Sparte"),
            ClerkUserId = Find(row.ClerkUserLegacyId, master.Users, "intQuotationUserID", "den Sachbearbeiter"),
            ConsultantUserId = Find(row.ConsultantUserLegacyId, master.Users, "intExternalUserID", "den Berater/Vermittler"),
            SalesUserId = Find(row.SalesUserLegacyId, master.Users, "intAccountManagerUserID", "den Verkäufer"),
            CustomerId = Find(row.CustomerLegacyId, lookups.Customers, "intCustomerID", "den Kunden"),
            AddressId = FindAddress(row.AddressLegacyId, "intAddrID", "die Kundenadresse"),
            ContactId = Find(row.ContactLegacyId, lookups.Contacts, "intAddrDID", "die Kontaktperson"),
            InvoiceAddressId = FindAddress(row.InvoiceAddressLegacyId, "intAcountAddrID", "die Rechnungsadresse"),
            InvoiceContactId = Find(row.InvoiceContactLegacyId, lookups.Contacts, "intAcountAddrDID", "die Kontaktperson der Rechnungsadresse"),
            ContactPerson1 = Line(row.ContactPerson1, Offer.ContactPersonMaxLength, "strContacPerson1"),
            ContactPerson2 = Line(row.ContactPerson2, Offer.ContactPersonMaxLength, "strContacPerson2"),
            ContactPhone1 = Line(row.ContactPhone1, Offer.ContactPhoneMaxLength, "strContacTel1"),
            ContactPhone2 = Line(row.ContactPhone2, Offer.ContactPhoneMaxLength, "strContacTel2"),
            ContactMobile = Line(row.ContactMobile, Offer.ContactPhoneMaxLength, "strContactMobile"),
            ContactFax = Line(row.ContactFax, Offer.ContactPhoneMaxLength, "strContactFax"),
            ContactEmail = Line(row.ContactEmail, Offer.ContactEmailMaxLength, "strContactEMail"),
            ReachableFrom = OfferLegacyMapping.ToTime(row.ContactTime1),
            ReachableTo = OfferLegacyMapping.ToTime(row.ContactTime2),
            ContactTypeNumber = TypeNumber(row.ContactTypeNumber, "intContactType"),
            DeliveryTypeNumber = TypeNumber(row.DeliveryTypeNumber, "intDeliveryType"),
            PaymentTermNumber = TypeNumber(row.PaymentTermNumber, "intPaymentType"),
            Reference = Line(row.Reference, Offer.ReferenceMaxLength, "strCustomerOrderNo1"),
            VolumeText = Plain(row.VolumeText, Offer.LongTextMaxLength, "strVolume"),
            ObjectText = Plain(row.ObjectText, Offer.LongTextMaxLength, "strValue"),
            Language = language,
            CleaningCompanyAddressId = FindAddress(row.CleaningCompanyAddressLegacyId, "intCleaningOfferAddrID", "die Reinigungsfirma"),
            CleaningStatusNumber = TypeNumber(row.CleaningStatusNumber, "intCleaningOfferStatus"),
            IntroText = texts[nameof(Offer.IntroText)],
            OurServicesText = texts[nameof(Offer.OurServicesText)],
            YourServicesText = texts[nameof(Offer.YourServicesText)],
            SpecialText = texts[nameof(Offer.SpecialText)],
            RemarksText = texts[nameof(Offer.RemarksText)],
            ClosingText = texts[nameof(Offer.ClosingText)],
            FreightText = texts[nameof(Offer.FreightText)],
            InternalNotes = Plain(row.Notes, Offer.InternalNotesMaxLength, "strNotes"),
        };

        var pricing = new OfferPricingData(
            Find(row.PriceListLegacyId, master.PriceLists, "intPriceID", "die Preisliste"),
            currencyId,
            rate,
            row.IsFlatRate,
            row.GrossFlatRate,
            row.GrossFlatRateForeign,
            discount);

        var agents = new OfferAgentsData(
            FindAddress(row.BookingAgentAddressLegacyId, "intAgentAddrID", "den Buchungsagenten"),
            Find(row.BookingAgentContactLegacyId, lookups.Contacts, "intAgentAddrDID", "die Kontaktperson des Buchungsagenten"),
            FindAddress(row.OriginAgentAddressLegacyId, "intOriginAgentAddrID", "den Absenderagenten"),
            Find(row.OriginAgentContactLegacyId, lookups.Contacts, "intOriginAgentAddrDID", "die Kontaktperson des Absenderagenten"),
            FindAddress(row.DestinationAgentAddressLegacyId, "intDestinationAgentAddrID", "den Empfängeragenten"),
            Find(row.DestinationAgentContactLegacyId, lookups.Contacts, "intDestinationAgentAddrDID", "die Kontaktperson des Empfängeragenten"));

        return new OfferLegacyData
        {
            LegacyId = id,
            Number = (row.Number ?? string.Empty).Trim() is { Length: > 0 } number ? number : "-",
            Data = data,
            Pricing = pricing,
            Agents = agents,
            StatusNumber = status,
            DeclineReasonNumber = declineReason,
            DeclineText = declineText,
            Stages = MapStages(session, bundle, language, notes),
        };
    }

    private static List<OfferLegacyStage> MapStages(Session session, Bundle bundle, string language, OfferImportNotes notes)
    {
        var active = bundle.Stages.Where(stage => !stage.IsDeleted).OrderBy(stage => stage.Id).ToList();
        var activeIds = active.Select(stage => stage.Id).ToHashSet();
        var numbers = OfferLegacyMapping.AssignStageNumbers(active.Select(stage => (stage.Id, stage.Number)), []);
        var addressesByStage = bundle.Addresses
            .Where(address => !address.IsDeleted)
            .GroupBy(address => address.StageLegacyId)
            .ToDictionary(group => group.Key, group => group.OrderBy(address => address.SortOrder ?? int.MaxValue).ThenBy(address => address.Id).ToList());

        foreach (var orphan in bundle.Addresses.Where(address => !address.IsDeleted && !activeIds.Contains(address.StageLegacyId)))
        {
            notes.Add("Etappenadresse ohne (nicht gelöschte) Etappe; nicht übernommen", AddressKey, orphan.Id);
        }

        var result = new List<OfferLegacyStage>(active.Count);
        foreach (var stage in active)
        {
            var number = numbers[stage.Id];
            if (stage.Number != number)
            {
                notes.Add("intTaskNumber leer, 0 oder in der Offerte doppelt; nächste freie Nummer vergeben", StageKey, stage.Id);
            }

            if (stage.StatusNumber != 0)
            {
                notes.Add("intStatus der Etappe gesetzt (nicht übernommen)", StageKey, stage.Id);
            }

            if (OfferLegacyMapping.ToDate(stage.PlannedDate) is not null)
            {
                notes.Add("dtmPlannedDate der Etappe gesetzt (nicht übernommen)", StageKey, stage.Id);
            }

            var stageTexts = bundle.StageTexts.Where(text => text.StageLegacyId == stage.Id).ToList();
            var name = OfferLegacyMapping.ConvertLine(
                stageTexts.Where(text => text.TextNo == 1).Select(Candidate),
                language,
                OfferStage.NameMaxLength);
            if (name.IsShortened)
            {
                notes.Add($"Bezeichnung der Etappe länger als {OfferStage.NameMaxLength} Zeichen; gekürzt", StageKey, stage.Id);
            }

            var description = bundle.WithTexts
                ? OfferLegacyMapping.ConvertRich(stageTexts.Where(text => text.TextNo == 2).Select(Candidate), language, OfferStage.DescriptionMaxLength)
                : OfferConvertedText.Empty;
            if (description.Value.Length > 0 && description.WasRtf)
            {
                notes.Count("Textfelder aus RTF gewandelt");
            }

            if (description.Lost.Count > 0)
            {
                notes.FormattingLost.Add(new OfferFormattingLoss(bundle.Row.Id, stage.Id, nameof(OfferStage.DescriptionText), description.Language, description.Lost));
            }

            var dateTimeText = OfferLegacyMapping.FitLine(stage.DateTimeText, OfferStage.DateTimeTextMaxLength, out var dateTimeShortened);
            if (dateTimeShortened)
            {
                notes.Add($"strDateTimeDesc länger als {OfferStage.DateTimeTextMaxLength} Zeichen; gekürzt", StageKey, stage.Id);
            }

            var data = new OfferStageData(
                name.Value,
                description.Value,
                OfferLegacyMapping.ToDate(stage.DateFrom),
                OfferLegacyMapping.ToDate(stage.DateTo),
                OfferLegacyMapping.ToTime(stage.TimeFrom),
                OfferLegacyMapping.ToTime(stage.TimeTo),
                dateTimeText,
                stage.IsOption);

            var stageAddresses = new List<OfferLegacyStageAddress>();
            var sortOrder = 0;
            foreach (var address in addressesByStage.GetValueOrDefault(stage.Id) ?? [])
            {
                sortOrder = address.SortOrder is { } sort && sort > sortOrder ? sort : sortOrder + 1;
                stageAddresses.Add(new OfferLegacyStageAddress(address.Id, sortOrder, MapAddress(session, address, notes)));
            }

            result.Add(new OfferLegacyStage(stage.Id, number, data, stageAddresses));
        }

        return result;
    }

    private static OfferStageAddressData MapAddress(Session session, LegacyOfferAddressRow row, OfferImportNotes notes)
    {
        string Text(string? value, int maxLength, string column)
        {
            var result = OfferLegacyMapping.FitLine(value, maxLength, out var shortened);
            if (shortened)
            {
                notes.Add($"{column}: länger als {maxLength} Zeichen; gekürzt", AddressKey, row.Id);
            }

            return result;
        }

        Guid? country = null;
        if (row.CountryLegacyId > 0)
        {
            if (session.Master.Countries.TryGetValue(row.CountryLegacyId, out var countryId))
            {
                country = countryId;
            }
            else
            {
                notes.Add("intCountryID: Land gibt es im neuen System nicht; ohne Land übernommen", AddressKey, row.Id, row.CountryLegacyId);
            }
        }

        var remarks = OfferLegacyMapping.ToPlain(row.Remarks, out var wasRtf);
        if (wasRtf)
        {
            notes.Add("strRemarks: formatierter Text (RTF); als reiner Text übernommen", AddressKey, row.Id);
        }

        remarks = OfferLegacyMapping.FitPlain(remarks, OfferStageAddress.RemarksMaxLength, out var remarksShortened);
        if (remarksShortened)
        {
            notes.Add($"strRemarks: länger als {OfferStageAddress.RemarksMaxLength} Zeichen; gekürzt", AddressKey, row.Id);
        }

        return new OfferStageAddressData
        {
            TypeNumber = Math.Max(0, row.TypeNumber),
            CompanyName = Text(row.CompanyName, OfferStageAddress.TextMaxLength, "strCompanyName"),
            Name = Text(row.Name, OfferStageAddress.TextMaxLength, "strName"),
            FirstName = Text(row.FirstName, OfferStageAddress.TextMaxLength, "strFirstName"),
            Street1 = Text(row.Street1, OfferStageAddress.TextMaxLength, "strAddress1"),
            Street2 = Text(row.Street2, OfferStageAddress.TextMaxLength, "strAddress2"),
            Zip = Text(row.Zip, OfferStageAddress.TextMaxLength, "strZip"),
            City = Text(row.City, OfferStageAddress.TextMaxLength, "strCity"),
            CountryId = country,
            Phone1 = Text(row.Phone1, OfferStageAddress.PhoneMaxLength, "strPhone1"),
            Phone2 = Text(row.Phone2, OfferStageAddress.PhoneMaxLength, "strPhone2"),
            Mobile = Text(row.Mobile, OfferStageAddress.PhoneMaxLength, "strMobile"),
            Floor = Text(row.Floor, OfferStageAddress.TextMaxLength, "strFloor"),
            Distance = Text(row.Distance, OfferStageAddress.TextMaxLength, "strDistance"),
            Elevator = Text(row.Elevator, OfferStageAddress.TextMaxLength, "strElevator"),
            Remarks = remarks,
        };
    }

    /// <summary>Zählt die Spalten des Kopfs ohne Feld im neuen System (Entwurf 2.5) und die Rabatte 2 bis 4 (F-01).</summary>
    private static void CountUnused(LegacyOfferRow row, OfferImportNotes notes)
    {
        var unused = row.Unused;
        void Note(bool hasValue, string column)
        {
            if (hasValue)
            {
                notes.Add($"{column} mit Wert (Spalte ohne Feld, nicht übernommen)", OfferKey, row.Id);
            }
        }

        Note(unused.OrderType != 0, "intOrderTyp");
        Note(unused.IsResponsiblePersonFilled, "strResponsiblePerson");
        Note(unused.IsExport, "IsExport");
        Note(unused.IsCashInvoice, "IsCashInvoice");
        Note(unused.IsNotAccepted, "IsNotAccepted");
        Note(unused.CarrierType != 0, "intCarrierType");
        Note(unused.WeightKg != 0m, "decWeightKg");
        Note(unused.WeightLbs != 0m, "decWeightLbs");
        Note(OfferLegacyMapping.ToDate(unused.PickupDate) is not null, "dtmPickupDate");
        Note(OfferLegacyMapping.ToDate(unused.DeliveryDate) is not null, "dtmDeliveryDate");
        Note(OfferLegacyMapping.ToDate(unused.PackingDate) is not null, "dtmPackingDate");
        Note(unused.CollisCount != 0, "intNoOfCollis");
        Note(unused.IsDurationFilled, "strDuration");
        Note(unused.SuccessType != 0, "intQuotationSuccessType");
        if (unused.Discount2 != 0m || unused.Discount3 != 0m || unused.Discount4 != 0m)
        {
            notes.Add("decDiscount2, decDiscount3 oder decDiscount4 ungleich 0 (Rabatte 2 bis 4 entfallen, F-01)", OfferKey, row.Id);
        }
    }

    // ---- Zähler -----------------------------------------------------------------------------

    /// <summary>
    /// Übernimmt die Zählerstände der Offertnummern aus <c>xst_AutoId</c>. Ein vorhandener Zähler wird
    /// nur erhöht, nie gesenkt; der Vergeber gleicht zusätzlich mit den vergebenen Nummern ab.
    /// </summary>
    private static async Task ImportCountersAsync(Session session, string directory, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, CounterFile);
        if (!File.Exists(path))
        {
            session.Report.Issues.Add($"Die Datei {CounterFile} fehlt; es wurden keine Zählerstände übernommen (der Vergeber gleicht mit den vergebenen Nummern ab).");
            return;
        }

        var legacy = new Dictionary<string, int>(StringComparer.Ordinal);
        var other = 0;
        await using (var rows = OfferJsonRows<LegacyOfferCounterRow>.Open(path, LegacyOfferCounterRow.Parse, cancellationToken))
        {
            while (await rows.NextAsync() is { } row)
            {
                var name = (row.Name ?? string.Empty).Trim();
                if (!OfferLegacyMapping.IsOfferCounterName(name) || row.LastNumber <= 0)
                {
                    other++;
                    continue;
                }

                legacy[name] = Math.Max(legacy.GetValueOrDefault(name), row.LastNumber);
            }
        }

        var context = session.Context;
        var stored = await context.Set<OfferNumberCounter>()
            .AsTracking()
            .Where(counter => counter.TenantId == session.TenantId)
            .ToDictionaryAsync(counter => counter.CounterName, StringComparer.Ordinal, cancellationToken);

        var added = 0;
        var raised = 0;
        var kept = 0;
        var withoutDepartment = new List<string>();
        foreach (var (name, lastNumber) in legacy.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            if (!session.Master.DepartmentAbbreviations.Contains(name[..^4]))
            {
                withoutDepartment.Add(name);
            }

            if (stored.TryGetValue(name, out var counter))
            {
                if (counter.LastNumber < lastNumber)
                {
                    context.Entry(counter).Property(entry => entry.LastNumber).CurrentValue = lastNumber;
                    raised++;
                }
                else
                {
                    kept++;
                }

                continue;
            }

            context.Set<OfferNumberCounter>().Add(OfferNumberCounter.FromLegacy(session.TenantId, name, lastNumber));
            added++;
        }

        if (!session.DryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        context.ChangeTracker.Clear();
        session.Notes.Count("Zähler (xst_AutoId) übernommen", added);
        session.Notes.Count("Zähler (xst_AutoId) erhöht", raised);
        session.Notes.Count("Zähler (xst_AutoId) unverändert", kept);
        session.Notes.Count("Zeilen aus xst_AutoId ohne Offertzähler (übergangen)", other);
        if (withoutDepartment.Count > 0)
        {
            session.Report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{withoutDepartment.Count} übernommene Zähler beginnen mit keiner Abkürzung eines Bereichs des Mandanten (andere Firma oder geänderte Abkürzung): {string.Join(", ", withoutDepartment)}."));
        }
    }

    // ---- Hilfen -----------------------------------------------------------------------------

    private static OfferTextCandidate Candidate(LegacyOfferTextRow row) =>
        new(OfferLegacyMapping.LanguageOf(row.LanguageCode), row.LanguageId, row.DetailId, row.Text);

    private static OfferTextCandidate Candidate(LegacyOfferStageTextRow row) =>
        new(OfferLegacyMapping.LanguageOf(row.LanguageCode), row.LanguageId, row.DetailId, row.Text);

    /// <summary>Belegt die Nummer für die Offerte; trägt sie schon eine andere, die Ersatznummer «… (alt …)».</summary>
    private static string Reserve(Session session, int legacyId, string number, Outcome outcome)
    {
        var result = IsFree(session, number, legacyId) ? number : OfferLegacyMapping.AlternativeNumber(number, legacyId);
        if (!string.Equals(result, number, StringComparison.Ordinal))
        {
            outcome.Notes.Add("Offertnummer im neuen System schon vergeben; übernommen als «Nummer (alt intQuotationID)»", OfferKey, legacyId);
        }

        session.TakenNumbers[result] = legacyId;
        outcome.ReservedNumbers.Add(result);
        return result;
    }

    private static bool IsFree(Session session, string number, int legacyId) =>
        !session.TakenNumbers.TryGetValue(number, out var owner) || owner == legacyId;

    private static void StampStage(Session session, OfferStage stage, LegacyOfferStageRow row)
    {
        stage.SetTenant(session.TenantId);
        OfferImportStamps.Apply(stage, row.Stamp);
    }

    private static void StampAddress(Session session, OfferStageAddress address, LegacyOfferAddressRow row)
    {
        address.SetTenant(session.TenantId);
        OfferImportStamps.Apply(address, row.Stamp);
    }

    private static DateTimeOffset DeletedAt(Session session, LegacyStamp stamp) =>
        stamp.UpdatedAt is { } updatedAt ? OfferImportStamps.ToOffset(updatedAt) : session.StartedAt;

    private static string JoinIds(IEnumerable<int> ids) =>
        string.Join(", ", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Eine Offerte des Exports mit allen Zeilen, die zu ihr gehören.</summary>
    private sealed record Bundle(
        LegacyOfferRow Row,
        DateOnly? OfferDate,
        List<LegacyOfferStageRow> Stages,
        List<LegacyOfferAddressRow> Addresses,
        List<LegacyOfferTextRow> Texts,
        List<LegacyOfferStageTextRow> StageTexts,
        bool WithTexts);

    /// <summary>Eine bereits übernommene Offerte mit allen geladenen Etappen und Adressen (auch gelöschten).</summary>
    private sealed record ExistingOffer(Offer Offer, List<OfferStage> Stages, List<OfferStageAddress> Addresses);

    /// <summary>Was mit einer Offerte geschah; zählt erst nach dem Speichern.</summary>
    private sealed class Outcome(int legacyId)
    {
        public int LegacyId { get; } = legacyId;

        public OutcomeKind Kind { get; set; } = OutcomeKind.Unchanged;

        public OfferImportNotes Notes { get; } = new();

        public List<string> ReservedNumbers { get; } = [];
    }

    private sealed class Session
    {
        public required IServiceProvider Services { get; init; }

        public required QuotationDbContext Context { get; init; }

        public required Guid TenantId { get; init; }

        public required int LegacyCompanyId { get; init; }

        public required bool DryRun { get; init; }

        public required OfferImportOptions Options { get; init; }

        public required OfferMasterData Master { get; init; }

        public required OfferImportReport Report { get; init; }

        public OfferImportNotes Notes { get; } = new();

        public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;

        /// <summary>Geplante Offertnummer je <c>intQuotationID</c> (<see cref="OfferLegacyMapping.PlanNumbers"/>).</summary>
        public IReadOnlyDictionary<int, string> PlannedNumbers { get; set; } = new Dictionary<int, string>();

        /// <summary>Schlüssel des Altsystems der bereits übernommenen Offerten.</summary>
        public HashSet<int> Imported { get; set; } = [];

        /// <summary>Vergebene Nummern nicht gelöschter Offerten → <c>intQuotationID</c> (0 = Offerte des neuen Systems).</summary>
        public Dictionary<string, int> TakenNumbers { get; } = new(StringComparer.Ordinal);
    }
}
