using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Tests.Offers;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class OfferTestUser : ICurrentUser
{
    public static readonly Guid AnnaId = Guid.Parse("0a0a0000-0000-4000-8000-00000000a001");

    private readonly HashSet<string> _permissions;

    public OfferTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id { get; init; } = new UserId(AnnaId);

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Lesen, ändern, löschen; kein Administrator.</summary>
    public static OfferTestUser Editor() => new(OfferPermissions.View, OfferPermissions.Edit, OfferPermissions.Delete);

    /// <summary>Wie <see cref="Editor"/>, dazu Administrator.</summary>
    public static OfferTestUser Administrator() =>
        new(OfferPermissions.View, OfferPermissions.Edit, OfferPermissions.Delete, OfferPermissions.Administrator);

    public static OfferTestUser Reader() => new(OfferPermissions.View);

    public static OfferTestUser SignedInOnly() => new();
}

/// <summary>Uhr mit festem Zeitpunkt: 25.11.2026, 09:00 UTC.</summary>
internal sealed class OfferTestClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>
/// Repository im Arbeitsspeicher. Gelöschte Offerten bleiben in der Liste, sind aber wie im echten
/// Speicher nicht mehr sichtbar. Die Suche bildet die Kriterien des echten Speichers nach.
/// </summary>
internal sealed class InMemoryOfferRepository : IOfferRepository
{
    private readonly List<Offer> _items = [];

    public IReadOnlyList<Offer> All => _items;

    public IEnumerable<Offer> Visible => _items.Where(offer => !offer.IsDeleted);

    public int Updates { get; private set; }

    public OfferSearchCriteria? LastCriteria { get; private set; }

    public Task<Offer?> GetByIdAsync(OfferId id, CancellationToken cancellationToken = default) => GetWithStagesAsync(id, cancellationToken);

    public Task<Offer?> GetWithStagesAsync(OfferId id, CancellationToken ct) =>
        Task.FromResult(Visible.FirstOrDefault(offer => offer.Id == id));

    public Task AddAsync(Offer entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(Offer entity) => Updates++;

    public void Remove(Offer entity) => entity.MarkDeleted(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero), "anna");

    public Task<bool> ExistsAsync(OfferId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.Any(offer => offer.Id == id));

    public Task<OfferSearchResult> SearchAsync(OfferSearchCriteria criteria, int skip, int take, CancellationToken ct)
    {
        LastCriteria = criteria;
        var query = Visible.Where(offer => Matches(offer, criteria)).ToList();
        var page = query
            .OrderByDescending(offer => offer.OfferDate)
            .ThenByDescending(offer => offer.Number, StringComparer.Ordinal)
            .Skip(skip)
            .Take(take)
            .ToList();
        return Task.FromResult(new OfferSearchResult(page, query.Count));
    }

    public Task<int> GetHighestFollowUpSequenceAsync(OfferId sourceId, CancellationToken ct) =>
        Task.FromResult(_items.Where(offer => offer.FollowUpOfOfferId == sourceId).Select(offer => offer.FollowUpSequence ?? 0).DefaultIfEmpty(0).Max());

    public Task<bool> HasFollowUpCopiesAsync(OfferId sourceId, CancellationToken ct) =>
        Task.FromResult(Visible.Any(offer => offer.FollowUpOfOfferId == sourceId));

    public Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken ct) =>
        Task.FromResult(Visible.Any(offer => offer.CurrencyId == currencyId));

    private static bool Matches(Offer offer, OfferSearchCriteria criteria)
    {
        bool Contains(string value, string? part) => part is null || value.Contains(part.Trim(), StringComparison.OrdinalIgnoreCase);

        foreach (var word in (criteria.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var found = Contains(offer.Number, word)
                || Contains(offer.Title, word)
                || offer.Stages.Any(stage => stage.Addresses.Any(address =>
                    Contains(address.Name, word) || Contains(address.FirstName, word) || Contains(address.CompanyName, word)));
            if (!found)
            {
                return false;
            }
        }

        return (criteria.DepartmentId is not { } department || offer.DepartmentId == department)
            && (criteria.BranchId is not { } branch || offer.BranchId == branch)
            && (criteria.DateFrom is not { } from || offer.OfferDate >= from)
            && (criteria.DateTo is not { } to || offer.OfferDate <= to)
            && (criteria.StatusNumbers is not { Count: > 0 } statuses || statuses.Contains(offer.StatusNumber))
            && (criteria.StatusTo is not { } statusTo || offer.StatusNumber <= statusTo)
            && (criteria.ClerkUserIds is not { Count: > 0 } clerks || (offer.ClerkUserId is { } clerk && clerks.Contains(clerk)))
            && (criteria.AddressIds is not { Count: > 0 } addresses || (offer.AddressId is { } address && addresses.Contains(address)))
            && (criteria.CustomerId is not { } customer || offer.CustomerId == customer)
            && Contains(offer.Reference, string.IsNullOrWhiteSpace(criteria.Reference) ? null : criteria.Reference)
            && (string.IsNullOrWhiteSpace(criteria.LoadingCity) || offer.Stages.Any(stage => stage.Addresses.Any(address =>
                address.TypeNumber == OfferStageAddress.LoadingType && Contains(address.City, criteria.LoadingCity))));
    }
}

internal sealed class InMemoryOfferEventRepository : IOfferEventRepository
{
    public List<OfferEvent> Entries { get; } = [];

    public Task AddAsync(OfferEvent entry, CancellationToken ct)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OfferEvent>> ListByOfferAsync(OfferId offerId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferEvent>>(Entries.Where(entry => entry.OfferId == offerId).OrderByDescending(entry => entry.OccurredAt).ToList());
}

/// <summary>Vergeber nach derselben Regel wie die Datenbank (<see cref="OfferNumbers.Next"/>), mit den Nummern des Repositorys.</summary>
internal sealed class TestOfferNumberAllocator(InMemoryOfferRepository offers) : IOfferNumberAllocator
{
    private readonly Dictionary<string, int> _counters = new(StringComparer.Ordinal);

    public List<(string? Abbreviation, int Year)> Calls { get; } = [];

    public void SetCounter(string counterName, int lastNumber) => _counters[counterName] = lastNumber;

    public Task<string> NextAsync(string? abbreviation, int year, CancellationToken ct)
    {
        Calls.Add((abbreviation, year));
        var name = OfferNumbers.CounterName(abbreviation, year);
        var highest = offers.All
            .Select(offer => OfferNumbers.RunningNumberOf(offer.Number, name))
            .Where(running => running is not null)
            .DefaultIfEmpty(null)
            .Max();
        var next = OfferNumbers.Next(_counters.TryGetValue(name, out var counter) ? counter : null, highest);
        _counters[name] = next;
        return Task.FromResult(OfferNumbers.Format(name, next));
    }
}

internal sealed class TestDepartmentDirectory : IOfferDepartmentDirectory
{
    public static readonly Guid ZurichId = Guid.Parse("0a0a0000-0000-4000-8000-0000000000d1");
    public static readonly Guid BaselId = Guid.Parse("0a0a0000-0000-4000-8000-0000000000d2");
    public static readonly Guid ZurichRemovalsId = Guid.Parse("0a0a0000-0000-4000-8000-0000000000b1");
    public static readonly Guid BaselStorageId = Guid.Parse("0a0a0000-0000-4000-8000-0000000000b2");

    public Dictionary<Guid, OfferDepartment> Departments { get; } = new()
    {
        [ZurichId] = new OfferDepartment(ZurichId, "ZH", "Zürich", null, false, [new OfferDepartmentBranch(ZurichRemovalsId, "Privatumzug", false)]),
        [BaselId] = new OfferDepartment(BaselId, "BS", "Basel", null, false, [new OfferDepartmentBranch(BaselStorageId, "Lager", false)]),
    };

    public bool IsAvailable { get; init; } = true;

    public Task<Result<OfferDepartment>> GetAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Departments.TryGetValue(departmentId, out var department)
            ? Result.Ok(department)
            : Result.Fail<OfferDepartment>(new NotFoundError("Bereich", departmentId)));
}

internal sealed class TestUserContext : IOfferUserContext
{
    public Dictionary<Guid, Guid> Departments { get; } = new() { [OfferTestUser.AnnaId] = TestDepartmentDirectory.ZurichId };

    public Dictionary<int, Guid> LegacyUsers { get; } = [];

    public bool IsAvailable => true;

    public Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Departments.TryGetValue(userId, out var department) ? department : (Guid?)null);

    public Task<Guid?> FindUserIdByLegacyIdAsync(int legacyId, CancellationToken cancellationToken) =>
        Task.FromResult(LegacyUsers.TryGetValue(legacyId, out var user) ? user : (Guid?)null);
}

/// <summary>Teilnehmer, der festhält, was der Kern ihm meldet.</summary>
internal sealed class RecordingParticipant : IOfferStructureParticipant
{
    public List<OfferCopyContext> Copies { get; } = [];

    public List<(OfferId Offer, OfferStageId Source, OfferStageId Target)> StageCopies { get; } = [];

    public List<(OfferId Offer, OfferStageId Stage)> StageRemovals { get; } = [];

    public Task OfferCopiedAsync(OfferCopyContext context, CancellationToken ct)
    {
        Copies.Add(context);
        return Task.CompletedTask;
    }

    public Task StageCopiedAsync(OfferId offerId, OfferStageId source, OfferStageId target, CancellationToken ct)
    {
        StageCopies.Add((offerId, source, target));
        return Task.CompletedTask;
    }

    public Task StageRemovedAsync(OfferId offerId, OfferStageId stage, CancellationToken ct)
    {
        StageRemovals.Add((offerId, stage));
        return Task.CompletedTask;
    }
}

internal sealed class RecordingRecalculator : IOfferRecalculator
{
    public List<OfferId> Calls { get; } = [];

    public Task RecalculateAsync(OfferId id, CancellationToken ct)
    {
        Calls.Add(id);
        return Task.CompletedTask;
    }
}

internal sealed class FixedAmountReader(decimal total) : IOfferAmountReader
{
    public Task<IReadOnlyDictionary<OfferId, OfferAmounts>> GetAsync(IReadOnlyCollection<OfferId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<OfferId, OfferAmounts>>(
            ids.ToDictionary(id => id, _ => new OfferAmounts(total, 0m, total, null, null, total, 0m, total, false)));
}

internal sealed class RefusingDeletionGuard : IOfferDeletionGuard
{
    public Task<Result> CanDeleteAsync(OfferId id, CancellationToken ct) =>
        Task.FromResult(Result.Fail(new BusinessRuleError("Ein Dossier führt diese Offerte.")));
}

/// <summary>Kurzformen für Daten in den Tests.</summary>
internal static class OfferSamples
{
    public static readonly DateOnly Today = new(2026, 11, 25);

    public static OfferData Data(
        Guid? departmentId = null,
        int statusNumber = OfferStatus.Captured,
        string? title = "Umzug Muster",
        string? language = "de") =>
        new()
        {
            OfferDate = Today,
            FirstContactDate = Today,
            DepartmentId = departmentId ?? TestDepartmentDirectory.ZurichId,
            ClerkUserId = OfferTestUser.AnnaId,
            ConsultantUserId = OfferTestUser.AnnaId,
            StatusNumber = statusNumber,
            Title = title,
            Language = language,
        };

    public static OfferStageData Stage(string? name = "Umzug", DateOnly? from = null, DateOnly? to = null, bool isOption = false) =>
        new(name, string.Empty, from ?? Today, to, null, null, string.Empty, isOption);

    public static OfferStageAddressData Address(int type = OfferStageAddress.LoadingType, string? name = "Muster", string? city = "Zürich") =>
        new() { TypeNumber = type, Name = name, FirstName = "Anna", Street1 = "Bahnhofstrasse 1", Zip = "8001", City = city };

    /// <summary>Eine Offerte mit einer Etappe, wie «Neu» sie anlegt.</summary>
    public static Offer NewOffer(string number = "ZH2026-1001", Guid? departmentId = null, OfferData? data = null)
    {
        var offer = Offer.Create(data ?? Data(departmentId), number, OfferId.New());
        offer.AddStage(Stage());
        return offer;
    }
}
