using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Tests.MailTexts;
using Helios.Modules.Quotation.Tests.OfferPositions;
using Helios.Modules.Quotation.Tests.Offers;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Quotation.Tests.OfferMailing;

/// <summary>Uhr mit festem Zeitpunkt: Mittwoch, 25.11.2026, 09:00; Schweizer Zeit = UTC.</summary>
internal sealed class MailTestClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>Ausgang des Nachfassens im Arbeitsspeicher; die Kandidaten kommen aus dem Repository der Offerten.</summary>
internal sealed class InMemoryFollowUpRepository(InMemoryOfferRepository offers) : IOfferFollowUpRepository
{
    public List<OfferFollowUp> Items { get; } = [];

    public Task AddAsync(OfferFollowUp entry, CancellationToken ct)
    {
        Items.Add(entry);
        return Task.CompletedTask;
    }

    public Task<OfferFollowUp?> GetByIdAsync(OfferFollowUpId id, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(entry => entry.Id == id));

    public Task<IReadOnlyList<OfferFollowUp>> ListAsync(OfferId? offerId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferFollowUp>>(Items
            .Where(entry => offerId is not { } id || entry.SourceOfferId == id || entry.CopyOfferId == id)
            .Reverse()
            .Take(take)
            .ToList());

    public Task<IReadOnlyList<OfferFollowUp>> ListPendingAsync(int maxAttempts, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferFollowUp>>(Items.Where(entry => entry.IsRetryDue(maxAttempts)).Take(take).ToList());

    public Task<IReadOnlyList<OfferId>> ListCandidateIdsAsync(DateOnly offerDateUpTo, DateTimeOffset createdAfter, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferId>>(offers.Visible
            .Where(offer => offer.StatusNumber == OfferStatus.Captured && !offer.IsOrdered && offer.CreatedAt > createdAfter && offer.OfferDate <= offerDateUpTo)
            .OrderBy(offer => offer.OfferDate)
            .ThenBy(offer => offer.Number, StringComparer.Ordinal)
            .Select(offer => offer.Id)
            .Take(take)
            .ToList());
}

/// <summary>Speichern im Lauf: hält jeden Schritt im gemeinsamen Ablauf fest.</summary>
internal sealed class TestMailingTransaction(List<string> steps) : IOfferMailingTransaction
{
    public int Saves { get; private set; }

    public int Discards { get; private set; }

    /// <summary>Die nächste Speicherung meldet einen Konflikt.</summary>
    public bool FailNextSave { get; set; }

    public Task<Result> SaveAsync(CancellationToken ct)
    {
        if (FailNextSave)
        {
            FailNextSave = false;
            steps.Add("save-failed");
            return Task.FromResult(Result.Fail(new ConflictError("Die Offerte wurde gleichzeitig geändert.")));
        }

        Saves++;
        steps.Add("save");
        return Task.FromResult(Result.Ok());
    }

    public void Discard()
    {
        Discards++;
        steps.Add("discard");
    }
}

/// <summary>Mailversand, der festhält und wahlweise scheitert.</summary>
internal sealed class TestMailSender(List<string> steps) : IMailSender
{
    public List<MailMessage> Sent { get; } = [];

    public bool Fails { get; set; }

    public Task<Result> SendAsync(MailMessage message, CancellationToken cancellationToken)
    {
        if (Fails)
        {
            steps.Add("send-failed");
            return Task.FromResult(Result.Fail(new Helios.Shared.Application.Errors.Error(ErrorCodes.Technical.ExternalServiceUnavailable, "Der Mailserver ist nicht erreichbar.")));
        }

        Sent.Add(message);
        steps.Add("send");
        return Task.FromResult(Result.Ok());
    }
}

internal sealed class TestPdfBuilder : IOfferPdfBuilder
{
    public List<(OfferId Offer, Guid Template)> Calls { get; } = [];

    public bool Fails { get; set; }

    public Task<Result<OfferPdf>> BuildAsync(OfferId id, Guid templateId, CancellationToken ct)
    {
        Calls.Add((id, templateId));
        return Task.FromResult(Fails
            ? Result.Fail<OfferPdf>(new BusinessRuleError("Die Druckvorlage ist nicht für Offerten bestimmt."))
            : Result.Ok(new OfferPdf([0x25, 0x50, 0x44, 0x46], "Muster Anna ZH2026-1001.pdf", 1, ["Unbekannt"], [])));
    }
}

/// <summary>Vertrag der Vorlage als zweites PDF: ohne Vertrag <c>null</c>, wahlweise scheiternd.</summary>
internal sealed class TestContractPdfBuilder : IOfferContractPdfBuilder
{
    public List<(OfferId Offer, Guid Template)> Calls { get; } = [];

    /// <summary>Die Vorlage nennt einen Vertrag.</summary>
    public bool HasContract { get; set; } = true;

    public bool Fails { get; set; }

    public Task<Result<OfferPdf?>> BuildContractAsync(OfferId id, Guid templateId, CancellationToken ct)
    {
        Calls.Add((id, templateId));
        if (Fails)
        {
            return Task.FromResult(Result.Fail<OfferPdf?>(OfferPrintErrors.ContractEmpty("Umzugsvertrag")));
        }

        return Task.FromResult(Result.Ok<OfferPdf?>(HasContract
            ? new OfferPdf([0x25, 0x50, 0x44, 0x46, 0x2D], "Muster Anna ZH2026-1001-Vertrag.pdf", 1, ["Unbekannt", "SachbearbeiterInitialen"], ["Hinweis des Vertrags"])
            : null));
    }
}

internal sealed class TestAddressBook : IOfferAddressBook
{
    public Dictionary<Guid, OfferAddressEntry> Addresses { get; } = [];

    public bool IsAvailable => true;

    public Task<Result<OfferAddressEntry?>> GetAddressAsync(Guid addressId, Guid? contactId, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(Addresses.TryGetValue(addressId, out var entry) ? entry : null));

    public Task<Result<IReadOnlyDictionary<Guid, string>>> GetCountryNamesAsync(IReadOnlyCollection<Guid> countryIds, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>()));

    public Task<Result<int?>> GetCustomerNumberAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<int?>(null));

    public static OfferAddressEntry Entry(Guid id, string email) =>
        new(id, "Frau", "Sehr geehrte Frau", false, "", "Muster", "Anna", "", "", "Bahnhofstrasse 1", "", "8001", "Zürich", "CH", "Schweiz", "de", "", "", email, null);
}

internal sealed class TestPeople : IOfferPeople
{
    public bool IsAvailable => true;

    public bool HasContactDetails { get; set; } = true;

    public Task<Result<IReadOnlyList<OfferPersonEntry>>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<OfferPersonEntry>>(userIds
            .Select(id => HasContactDetails
                ? new OfferPersonEntry(id, "Beat Berater", "Beat", "Berater", "Umzugsberater", "044 111 22 33", "beat@firma.ch", true)
                : new OfferPersonEntry(id, "Beat Berater", "", "", "", "", "", false))
            .ToList()));
}

internal sealed class TestTypeTexts : IOfferTypeTexts
{
    public bool IsAvailable => true;

    public Task<Result<IReadOnlyDictionary<int, string>>> GetTextsAsync(int groupKey, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyDictionary<int, string>>(new Dictionary<int, string> { [2] = "30 Tage netto" }));
}

internal sealed class TestTemplates : IOfferTemplateSource
{
    public static readonly Guid TemplateId = Guid.Parse("0e0e0000-0000-4000-8000-0000000000e1");

    public Guid? MailTextId { get; set; }

    public Guid? MailTextBlockId { get; set; }

    public string Usage { get; set; } = "quotation";

    /// <summary>Abschnitt des Vertrags, den die Vorlage nennt; <c>null</c> ohne Vertrag.</summary>
    public Guid? ContractBlockId { get; set; }

    public bool IsAvailable => true;

    public Task<Result<IReadOnlyList<OfferTemplateOption>>> ListAsync(Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<OfferTemplateOption>>([new OfferTemplateOption(TemplateId, "Offerte Umzug", departmentId, "quotation")]));

    public Task<Result<OfferTemplateContent>> GetContentAsync(Guid templateId, string language, CancellationToken cancellationToken) =>
        Task.FromResult(templateId == TemplateId
            ? Result.Ok(new OfferTemplateContent(TemplateId, "Offerte Umzug", Usage, language, "", "", "", "", MailTextId, MailTextBlockId, null, ContractBlockId))
            : Result.Fail<OfferTemplateContent>(new NotFoundError("Druckvorlage", templateId)));
}

/// <summary>Druckmodell mit fester Empfängerin und festem Sachbearbeiter.</summary>
internal sealed class TestPrintModelLoader(InMemoryOfferRepository offers) : IOfferPrintModelLoader
{
    public string RecipientEmail { get; set; } = "anna@example.ch";

    public async Task<Result<OfferPrintSource>> LoadAsync(OfferId id, CancellationToken cancellationToken)
    {
        var offer = await offers.GetWithStagesAsync(id, cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferPrintSource>(new NotFoundError("Offerte", id.Value));
        }

        var model = new OfferPrintModel
        {
            Number = offer.Number,
            Language = offer.Language,
            PaymentTermText = "30 Tage netto",
            Recipient = new OfferPrintRecipient(["Frau", "Anna Muster"], "Muster", "Anna", "Sehr geehrte Frau Muster", "", "", RecipientEmail),
            Clerk = new OfferPrintPerson("Beat Berater", "Beat", "Berater", "Umzugsberater", "044 111 22 33", "beat@firma.ch"),
        };
        return Result.Ok(new OfferPrintSource(model, offer.DepartmentId, ["Die Benutzer sind noch nicht angeschlossen."]));
    }
}

/// <summary>Kopiert die Positionen einer Offerte in die Kopie (wie der Teilnehmer von Paket 2, ohne Rechnung).</summary>
internal sealed class CopyingPositionsParticipant(PositionTestPositions positions) : IOfferStructureParticipant
{
    public async Task OfferCopiedAsync(OfferCopyContext context, CancellationToken ct)
    {
        foreach (var position in await positions.ListByOfferAsync(context.Source, ct))
        {
            if (context.StageMap.TryGetValue(OfferStageId.From(position.StageId), out var target))
            {
                await positions.AddAsync(position.CopyTo(OfferPositionId.New(), context.Target.Value, target.Value), ct);
            }
        }
    }

    public Task StageCopiedAsync(OfferId offerId, OfferStageId source, OfferStageId target, CancellationToken ct) => Task.CompletedTask;

    public Task StageRemovedAsync(OfferId offerId, OfferStageId stage, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Alles, was die Handler von Mail und Nachfassen brauchen, im Arbeitsspeicher.</summary>
internal sealed class MailingWorld
{
    public static readonly Guid AddressId = Guid.Parse("0e0e0000-0000-4000-8000-0000000000a1");
    public static readonly Guid AddressWithoutEmailId = Guid.Parse("0e0e0000-0000-4000-8000-0000000000a2");
    public static readonly DateTimeOffset CreatedLongAgo = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

    public MailingWorld()
    {
        FollowUps = new InMemoryFollowUpRepository(Offers);
        Transaction = new TestMailingTransaction(Steps);
        MailSender = new TestMailSender(Steps);
        PrintModels = new TestPrintModelLoader(Offers);
        Addresses.Addresses[AddressId] = TestAddressBook.Entry(AddressId, "anna@example.ch");
        Addresses.Addresses[AddressWithoutEmailId] = TestAddressBook.Entry(AddressWithoutEmailId, "");
    }

    public List<string> Steps { get; } = [];

    public MailTestClock Clock { get; } = new();

    public InMemoryOfferRepository Offers { get; } = new();

    public InMemoryOfferEventRepository Events { get; } = new();

    public PositionTestPositions Positions { get; } = new();

    public RecordingRecalculator Recalculator { get; } = new();

    public InMemoryMailTextRepository MailTexts { get; } = new();

    public InMemoryFollowUpRepository FollowUps { get; }

    public TestMailingTransaction Transaction { get; }

    public TestMailSender MailSender { get; }

    public TestPdfBuilder PdfBuilder { get; } = new();

    public TestContractPdfBuilder ContractPdfBuilder { get; } = new();

    public TestAddressBook Addresses { get; } = new();

    public TestPeople People { get; } = new();

    public TestTypeTexts TypeTexts { get; } = new();

    public TestTemplates Templates { get; } = new();

    public TestPrintModelLoader PrintModels { get; }

    public decimal Total { get; set; } = 1000m;

    public OfferFollowUpSettings Settings { get; set; } = OfferFollowUpSettings.Default with { Enabled = true };

    public OfferMailSettings MailSettings { get; set; } = OfferMailSettings.Default;

    /// <summary>Der Systembenutzer des Hintergrunddienstes.</summary>
    public static ICurrentUser Job() =>
        new OfferTestUser(OfferPermissions.View, OfferPermissions.Edit, OfferMailPermissions.RunFollowUp) { Id = UserId.Empty };

    /// <summary>Eine offene Offerte mit Kundenadresse, Sachbearbeiter und Zahlungskondition, vor 30 Tagen erstellt.</summary>
    public Offer AddOffer(
        string number = "ZH2026-1001",
        DateOnly? offerDate = null,
        decimal discountPercent = 0m,
        bool isFlatRate = false,
        decimal flatTotal = 0m,
        Guid? addressId = null,
        Guid? departmentId = null)
    {
        var data = OfferSamples.Data(departmentId) with
        {
            OfferDate = offerDate ?? new DateOnly(2026, 11, 2),
            AddressId = addressId ?? AddressId,
            PaymentTermNumber = 2,
        };
        var offer = Offer.Create(data, number, OfferId.New());
        offer.AddStage(OfferSamples.Stage());
        offer.ChangePricing(offer.ToPricingData() with { DiscountPercent = discountPercent, IsFlatRate = isFlatRate, FlatTotal = flatTotal, FlatTotalForeign = flatTotal });
        offer.SetCreated(CreatedLongAgo, "anna");
        Offers.AddAsync(offer).GetAwaiter().GetResult();
        return offer;
    }

    /// <summary>Eine Position in der ersten Etappe der Offerte.</summary>
    public OfferPosition AddPosition(Offer offer, PriceLineKind kind, decimal discountPercent, bool isDiscountAllowed = true)
    {
        var position = OfferPosition.Create(
            OfferPositionId.New(),
            offer.Id.Value,
            offer.Stages[0].Id.Value,
            kind,
            Positions.All.Count + 1,
            new OfferPositionItem(Guid.NewGuid(), "A-100", "Umzugsmitarbeiter", 1, isDiscountAllowed, false, null),
            new OfferPositionValues(1m, kind == PriceLineKind.Service ? 2m : 0m, 100m, 100m, discountPercent));
        Positions.AddAsync(position).GetAwaiter().GetResult();
        return position;
    }

    /// <summary>Die Nachfass-Gruppe des Bereichs Zürich: 14 Tage, 5 % Rabatt, ein Textblock.</summary>
    public MailText AddFollowUpGroup(
        int daysBack = 14,
        decimal discountPercent = 5m,
        string title = "Ihre Offerte mit [[Rabatt]] % Rabatt",
        string body = "<p>[[BriefAnrede]]</p><p>Wir gewähren Ihnen zusätzlich [[Rabatt]] %. Zahlung: [[Zahlungskondition]].</p><p>[[Sachbearbeiter]], [[TelDirekt]], [[EMail]]</p>",
        Guid? departmentId = null)
    {
        var mailText = MailText.Create(
            MailTextId.New(),
            new MailTextSettings(departmentId ?? TestDepartmentDirectory.ZurichId, 1, "Nachfassen", MailTextUsage.QuotationFollowUp, daysBack, discountPercent),
            [new MailTextBlockData(null, 1, [new MailTextContent(LanguageCode.De, title, body)])]);
        MailTexts.AddAsync(mailText).GetAwaiter().GetResult();
        return mailText;
    }

    /// <summary>Ein Mailtext für die Offert-Mail (Verwendung «allgemein»), den die Druckvorlage nennt.</summary>
    public MailText AddQuotationMailText(string body = "<p>[[BriefAnrede]]</p><p>Beiliegend unsere Offerte. [[Sachbearbeiter]]</p>")
    {
        var mailText = MailText.Create(
            MailTextId.New(),
            new MailTextSettings(TestDepartmentDirectory.ZurichId, 1, "Offerte", MailTextUsage.General),
            [new MailTextBlockData(null, 1, [new MailTextContent(LanguageCode.De, "Offerte", body)])]);
        MailTexts.AddAsync(mailText).GetAwaiter().GetResult();
        Templates.MailTextId = mailText.Id.Value;
        Templates.MailTextBlockId = mailText.ActiveBlocks[0].Id.Value;
        return mailText;
    }

    public OfferJournal Journal(ICurrentUser user) => new(Events, user, Clock);

    public OfferFollowUpDispatcher Dispatcher() => new(MailSender, PdfBuilder, Offers, Settings, Clock);

    public RunOfferFollowUpHandler RunHandler(ICurrentUser? user = null)
    {
        var currentUser = user ?? Job();
        var journal = Journal(currentUser);
        var copier = new OfferCopier(
            Offers,
            new TestOfferNumberAllocator(Offers),
            new TestDepartmentDirectory(),
            journal,
            [new CopyingPositionsParticipant(Positions)],
            Clock);
        var planner = new OfferFollowUpPlanner(new FixedAmountReader(Total), Addresses, People, TypeTexts, Positions, Settings);
        var executor = new OfferFollowUpExecutor(copier, Offers, Positions, Recalculator, journal, FollowUps, Templates, Settings, MailSettings);
        return new RunOfferFollowUpHandler(
            FollowUps,
            Offers,
            MailTexts,
            new UnavailableOfferCurrencyRates(),
            planner,
            executor,
            Dispatcher(),
            Transaction,
            Settings,
            Clock,
            currentUser,
            NullLogger<RunOfferFollowUpHandler>.Instance);
    }

    public PrepareOfferMailHandler PrepareHandler(ICurrentUser user) =>
        new(Offers, Templates, MailTexts, PrintModels, MailSettings, user);

    public SendOfferMailHandler SendHandler(ICurrentUser user) =>
        new(Offers, PdfBuilder, ContractPdfBuilder, People, MailSender, Journal(user), MailSettings, user);

    public RetryOfferFollowUpHandler RetryHandler(ICurrentUser user) => new(FollowUps, Dispatcher(), user);

    public ListOfferFollowUpsHandler ListHandler(ICurrentUser user) => new(FollowUps, Settings, MailSettings, user);

    /// <summary>Die Nachfass-Kopien einer Offerte.</summary>
    public IReadOnlyList<Offer> CopiesOf(Offer offer) => Offers.All.Where(candidate => candidate.FollowUpOfOfferId == offer.Id).ToList();

    public static string RuleOf(IReadOnlyList<FluentResults.IError> errors) =>
        errors.Count > 0 && errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? (string)rule : string.Empty;
}
