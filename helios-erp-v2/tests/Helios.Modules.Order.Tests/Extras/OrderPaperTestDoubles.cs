using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Papers;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Order.Tests.Extras;

/// <summary>Namen und Anschriften im Arbeitsspeicher; zählt die Aufrufe.</summary>
internal sealed class TestPaperDirectory : IOrderPaperDirectory
{
    public bool IsAvailable { get; set; } = true;

    public List<OrderPaperAddress> Addresses { get; } = [];

    public List<OrderPaperCountry> Countries { get; } = [];

    public List<OrderPaperPerson> Users { get; } = [];

    public Dictionary<int, Dictionary<int, string>> Types { get; } = [];

    public List<OrderPaperResource> Resources { get; } = [];

    public Dictionary<Guid, string> Functions { get; } = [];

    public List<string> Calls { get; } = [];

    public Task<Result<IReadOnlyList<OrderPaperAddress>>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken)
    {
        Calls.Add("addresses");
        return Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperAddress>>(Addresses.Where(address => addressIds.Contains(address.Id)).ToList()));
    }

    public Task<Result<IReadOnlyList<OrderPaperCountry>>> GetCountriesAsync(IReadOnlyCollection<Guid> countryIds, string language, CancellationToken cancellationToken)
    {
        Calls.Add("countries");
        return Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperCountry>>(Countries.Where(country => countryIds.Contains(country.Id)).ToList()));
    }

    public Task<Result<IReadOnlyList<OrderPaperPerson>>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        Calls.Add("users");
        return Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperPerson>>(Users.Where(user => userIds.Contains(user.Id)).ToList()));
    }

    public Task<Result<IReadOnlyDictionary<int, string>>> GetTypeTextsAsync(int groupKey, string language, CancellationToken cancellationToken)
    {
        Calls.Add("types:" + groupKey);
        return Task.FromResult(Result.Ok<IReadOnlyDictionary<int, string>>(Types.TryGetValue(groupKey, out var texts) ? texts : new Dictionary<int, string>()));
    }

    public Task<Result<IReadOnlyList<OrderPaperResource>>> GetResourcesAsync(IReadOnlyCollection<OrderPaperResourceKey> resources, CancellationToken cancellationToken)
    {
        Calls.Add("resources");
        return Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperResource>>(
            Resources.Where(resource => resources.Contains(new OrderPaperResourceKey(resource.Kind, resource.Id))).ToList()));
    }

    public Task<Result<IReadOnlyDictionary<Guid, string>>> GetFunctionNamesAsync(IReadOnlyCollection<Guid> functionIds, CancellationToken cancellationToken)
    {
        Calls.Add("functions");
        return Task.FromResult(Result.Ok<IReadOnlyDictionary<Guid, string>>(Functions.Where(entry => functionIds.Contains(entry.Key)).ToDictionary()));
    }
}

/// <summary>Drucklayout im Arbeitsspeicher.</summary>
internal sealed class TestPrintLayoutSource : IOrderPrintLayoutSource
{
    public static readonly PrintLetterhead Letterhead = new() { SenderLine = "Muster Umzüge AG · Bahnhofstrasse 1 · 8001 Zürich" };

    public bool IsAvailable { get; set; } = true;

    public List<Guid> Departments { get; } = [];

    public Task<Result<OrderPrintLayout?>> GetAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        Departments.Add(departmentId);
        return Task.FromResult(Result.Ok<OrderPrintLayout?>(IsAvailable ? new OrderPrintLayout("Standard", PrintPageSetup.A4Portrait, Letterhead) : null));
    }
}

/// <summary>MwSt.-Sätze im Arbeitsspeicher.</summary>
internal sealed class TestVatRates : IOrderVatRates
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, decimal?> Rates { get; } = [];

    public Task<Result<IReadOnlyDictionary<Guid, decimal?>>> GetRatesOnAsync(DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyDictionary<Guid, decimal?>>(Rates));
}

/// <summary>Merkt sich das Druckdokument und liefert ein Muster-PDF.</summary>
internal sealed class RecordingPdfRenderer : IPdfRenderer
{
    public PrintDocument? Last { get; private set; }

    public string? FailWith { get; set; }

    public Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default)
    {
        Last = document;
        return FailWith is { } message
            ? throw new PrintDocumentException(message)
            : Task.FromResult(new RenderedPdf([0x25, 0x50, 0x44, 0x46], 2));
    }
}
