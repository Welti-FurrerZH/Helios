using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Printing;

/// <summary>Erfundene Muster und Doppel des WMS-Drucks.</summary>
internal static class WmsPrintSamples
{
    public static readonly Guid OrderId = Guid.Parse("0193a5c0-0000-7000-8000-00000000d001");
    public static readonly Guid TaskId = Guid.Parse("0193a5c0-0000-7000-8000-00000000d002");
    public static readonly Guid ClientId = Guid.Parse("0193a5c0-0000-7000-8000-00000000d003");
    public static readonly Guid ClientDepartmentId = Guid.Parse("0193a5c0-0000-7000-8000-00000000d004");
    public static readonly Guid OrderDepartmentId = Guid.Parse("0193a5c0-0000-7000-8000-00000000d005");
    public static readonly DateOnly Today = new(2026, 12, 16);

    public static WmsTaskPaperFacts Facts(bool shownInScheduling = false, DateOnly? from = null) =>
        new(
            OrderId,
            30000001,
            "Ausstellung Frühling",
            20261201001,
            OrderDepartmentId,
            Guid.Parse("0193a5c0-0000-7000-8000-00000000d006"),
            "de",
            "Muster Anna",
            "Beispiel Hans",
            "hans@example.invalid",
            "Kontakt Eva",
            "044 000 00 00",
            TaskId,
            1,
            "Anlieferung",
            from ?? new DateOnly(2026, 12, 18),
            null,
            new TimeOnly(6, 30),
            new TimeOnly(7, 0),
            "",
            shownInScheduling,
            "<p>Hinterer Eingang benutzen</p>",
            "Vorsicht Glas",
            [
                new WmsPaperAddress(1, "8000", "Zürich", "Lagerstrasse 1"),
                new WmsPaperAddress(2, "3000", "Bern", ""),
            ]);

    public static WmsClientPaperFacts Client(string header = "", string footer = "") =>
        new(ClientId, 17, "Galerie Muster", ClientDepartmentId, header, footer);

    public static IReadOnlyList<WmsDeliveryNoteLine> Lines() =>
    [
        new("ZZ-1", "Zebra Skulptur", 2m, 1, "L", "Foyer", 0, false, IsClientItem: true),
        new("NM-1", "Neues Sofa", 1m, 6, "Lieferung Neumobiliar", "", 1, false),
        new("AA-1", "Anhänger", 0m, 2, "R", "", 3, false),
        new("MIET", "Lagermiete", 5m, 1, "L", "", 3, true),
        new("PER", "Personal", 3m, 1, "L", "", 2, false),
    ];

    public static WmsDeliveryNotePaper Paper(bool shownInScheduling = false, WmsClientPaperFacts? client = null) =>
        new(Facts(shownInScheduling), client ?? Client(), Lines(), "de");

    public static WarehousePrintLayout Layout() =>
        new(
            Guid.Parse("0193a5c0-0000-7000-8000-00000000d007"),
            "Lager",
            "Bereich",
            new PrintPageSetup(210, 297, 30, 15, 25, 20, "Arial", 10),
            new PrintLetterhead { SenderLine = "Muster Transporte AG, Lagerweg 2, 8000 Zürich", HeaderRichText = "Kopf Layout", FooterRichText = "Fuss Layout" });

    public static WmsDeliveryNoteData Data(Guid? orderId = null, IReadOnlyList<WmsDeliveryNoteLine>? lines = null) =>
        new(
            TaskId,
            orderId ?? OrderId,
            30000001,
            1,
            "Ausstellung Frühling",
            "Anlieferung",
            new DateOnly(2026, 12, 18),
            20261201001,
            "REF",
            null,
            null,
            "",
            "de",
            ClientId,
            "Galerie Muster",
            Client(),
            lines ?? Lines());

    public static ICurrentUser User(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.Id.Returns(new UserId(Guid.Parse("0193a5c0-0000-7000-8000-00000000d0ff")));
        user.Permissions.Returns(permissions);
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }
}

/// <summary>P-WD1 im Speicher.</summary>
internal sealed class FakePaperSource : IWmsTaskPaperSource
{
    public bool IsAvailable { get; set; } = true;

    public Result<WmsTaskPaperFacts> Answer { get; set; } = Result.Ok(WmsPrintSamples.Facts());

    public Task<Result<WmsTaskPaperFacts>> GetAsync(Guid orderId, Guid taskId, CancellationToken cancellationToken) => Task.FromResult(Answer);
}

/// <summary>Daten des Lieferscheins von Teil 1 im Speicher.</summary>
internal sealed class FakeNoteData : IWmsDeliveryNoteData
{
    public Result<WmsDeliveryNoteData> Answer { get; set; } = Result.Ok(WmsPrintSamples.Data());

    public List<string> Languages { get; } = [];

    public Task<Result<WmsDeliveryNoteData>> GetAsync(Guid taskId, string language, CancellationToken cancellationToken)
    {
        Languages.Add(language);
        return Task.FromResult(Answer);
    }
}

/// <summary>
/// Hält alle Dokumente fest; eine Seite je Seitenwechsel plus eins. Lehnt wie der Druck mehr als 2'000 Bausteine ab
/// (<c>PrintDocumentChecker.MaxBlocks</c>). <see cref="Content"/> ersetzt den Inhalt (z. B. ein grosses PDF).
/// </summary>
internal sealed class RecordingRenderer : IPdfRenderer
{
    public List<PrintDocument> Documents { get; } = [];

    public Func<PrintDocument, bool>? FailsWhen { get; set; }

    public byte[]? Content { get; set; }

    public Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default)
    {
        Documents.Add(document);
        if (document.Blocks.Count > WmsPdfOutput.MaxBlocksPerDocument)
        {
            throw new PrintDocumentException($"Das Dokument hat {document.Blocks.Count} Bausteine; erlaubt sind höchstens 2'000.");
        }

        if (FailsWhen?.Invoke(document) == true)
        {
            throw new PrintDocumentException("Ein Bild ist nicht lesbar.");
        }

        var pages = document.Blocks.OfType<PrintPageBreak>().Count() + 1;
        return Task.FromResult(new RenderedPdf(Content ?? [0x25, 0x50, 0x44, 0x46, (byte)Documents.Count], pages));
    }
}

/// <summary>Fügt zusammen, indem es die Seiten zählt.</summary>
internal sealed class RecordingMerger : IPdfMerger
{
    public List<int> Calls { get; } = [];

    public Task<RenderedPdf> MergeAsync(IReadOnlyList<byte[]> pdfs, string title, CancellationToken cancellationToken = default)
    {
        Calls.Add(pdfs.Count);
        return Task.FromResult(new RenderedPdf([.. pdfs.SelectMany(pdf => pdf)], pdfs.Count * 1000));
    }
}

/// <summary>Uhr auf den 16.12.2026.</summary>
internal sealed class FixedClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    public DateOnly Today => WmsPrintSamples.Today;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}
