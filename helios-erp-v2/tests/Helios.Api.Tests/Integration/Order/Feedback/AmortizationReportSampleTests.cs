using System.Text;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Printing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.Feedback;

/// <summary>
/// Der Druck «Amortisation Packmaterial» durch die echte PDF-Bibliothek (<c>AddHeliosPrinting</c>):
/// Das Dokument von <see cref="BuildAmortizationReportHandler"/> lässt sich darstellen, auch über
/// mehrere Seiten und mit langen Bezeichnungen. Alle Daten sind erfunden. Ist die Umgebungsvariable
/// <c>HELIOS_PRINT_SAMPLES</c> gesetzt, schreibt der Test das PDF in diesen Ordner
/// («amortisation-packmaterial.pdf»), wie <c>OrderPaperSampleTests</c>.
/// </summary>
public sealed class AmortizationReportSampleTests : IDisposable
{
    private const string OutputVariable = "HELIOS_PRINT_SAMPLES";

    private static readonly Guid DepartmentId = Guid.Parse("7d7d0000-0000-4000-8000-0000000007d1");
    private static readonly Guid SchedulingDepartmentId = Guid.Parse("7d7d0000-0000-4000-8000-0000000007d2");
    private static readonly Guid CustomerId = Guid.Parse("7d7d0000-0000-4000-8000-0000000007c1");
    private static readonly Guid FirstDossier = Guid.Parse("7d7d0000-0000-4000-8000-0000000007a1");
    private static readonly Guid SecondDossier = Guid.Parse("7d7d0000-0000-4000-8000-0000000007a2");

    private readonly ServiceProvider _provider;

    public AmortizationReportSampleTests()
    {
        var services = new ServiceCollection();
        services.AddHeliosPrinting();
        _provider = services.BuildServiceProvider();
    }

    public void Dispose() => _provider.Dispose();

    [Fact]
    public async Task Die_Liste_laesst_sich_als_PDF_darstellen_auch_ueber_mehrere_Seiten()
    {
        var lines = SampleLines();
        var handler = Handler(lines);

        var result = await handler.Handle(
            new BuildAmortizationReport(DepartmentId, new DateOnly(2000, 1, 1), new DateOnly(2026, 11, 26), null, null, null, 75m),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.IsFailed ? result.Errors[0].Message : string.Empty);
        result.Value.PageCount.Should().BeGreaterThan(1);
        result.Value.FileName.Should().Be("Amortisation-Packmaterial-2000-01-01_2026-11-26.pdf");
        Encoding.ASCII.GetString(result.Value.Content, 0, 5).Should().Be("%PDF-");
        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(Path.Combine(folder, "amortisation-packmaterial.pdf"), result.Value.Content);
        }
    }

    [Fact]
    public async Task Auch_ohne_Zeilen_und_ohne_Drucklayout_entsteht_ein_PDF()
    {
        var handler = Handler([], withLayout: false);

        var result = await handler.Handle(
            new BuildAmortizationReport(null, default, default, null, null, null, 0m),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.IsFailed ? result.Errors[0].Message : string.Empty);
        result.Value.PageCount.Should().Be(1);
    }

    private BuildAmortizationReportHandler Handler(IReadOnlyList<AmortizationLine> lines, bool withLayout = true)
    {
        var reader = Substitute.For<IOrderFeedbackReader>();
        reader.ListAmortizationLinesAsync(Arg.Any<AmortizationFilter>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(lines));

        var dossiers = Substitute.For<IDossierDirectory>();
        dossiers.IsAvailable.Returns(true);
        dossiers.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DossierReference>>(
            [
                Dossier(FirstDossier, 300261101234),
                Dossier(SecondDossier, 4711),
            ]));

        var customers = Substitute.For<ICustomerDirectory>();
        customers.IsAvailable.Returns(true);
        customers.GetAsync(CustomerId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<CustomerReference?>(new CustomerReference(CustomerId, 1000, "Muster Kunststoffverarbeitung und Verpackungstechnik AG", null, null, null, 0, false, true)));

        var departments = Substitute.For<IDepartmentDirectory>();
        departments.IsAvailable.Returns(true);
        departments.GetAsync(DepartmentId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<DepartmentReference?>(new DepartmentReference(DepartmentId, 300, "UMZ", false)));
        departments.GetAsync(SchedulingDepartmentId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<DepartmentReference?>(new DepartmentReference(SchedulingDepartmentId, 310, "DISPO ZH", true)));

        var layouts = Substitute.For<IOrderPrintLayoutSource>();
        layouts.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(withLayout
                ? new OrderPrintLayout("Muster", PrintPageSetup.A4Portrait, new PrintLetterhead
                {
                    SenderLine = "Muster Umzüge AG · Bahnhofstrasse 1 · 8001 Zürich",
                    HeaderRichText = "<p><strong>Muster Umzüge AG</strong><br>Bahnhofstrasse 1<br>8001 Zürich</p>",
                    FooterRichText = "<p>Muster Umzüge AG · www.example.ch</p>",
                })
                : null)));

        var clock = Substitute.For<IDateTimeProvider>();
        clock.Today.Returns(new DateOnly(2026, 11, 26));

        var user = Substitute.For<ICurrentUser>();
        user.HasPermission(FeedbackPermissions.View).Returns(true);

        return new BuildAmortizationReportHandler(
            reader,
            Substitute.For<IOrderTaskRepository>(),
            dossiers,
            customers,
            departments,
            layouts,
            _provider.GetRequiredService<IPdfRenderer>(),
            clock,
            user);
    }

    private static DossierReference Dossier(Guid id, long number) =>
        new(id, number, CustomerId, DepartmentId, null, new BusinessResponsibles(null, null, null), null, null, true, true, null, false);

    /// <summary>Zwei Dossiers und ein Auftrag ohne Dossier; 40 Etappen mit Verkauf und Miete, rund 250 Zeilen.</summary>
    private static List<AmortizationLine> SampleLines()
    {
        string[] sale =
        [
            "Umzugskarton Standard 60 × 40 × 40 cm",
            "Bücherkarton",
            "Seidenpapier weiss, Bogen 50 × 75 cm, Paket zu 10 kg, für Geschirr, Gläser und empfindliche Oberflächen",
            "Luftpolsterfolie 1 m × 50 m",
            "Klebeband braun",
        ];
        string[] rent = ["Kleiderbox mit Stange", "Möbeldecke", "Rollbrett"];
        var lines = new List<AmortizationLine>();
        for (var index = 0; index < 40; index++)
        {
            Guid? dossier = index / 4 < 4 ? FirstDossier : index / 4 < 8 ? SecondDossier : null;
            var orderNumber = 30_000_001 + (index / 4);
            var orderId = new Guid(orderNumber, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);
            var taskId = new Guid(orderNumber, (short)(index % 4 + 1), 0, 0, 0, 0, 0, 0, 0, 0, 2);
            Guid? scheduling = index % 3 == 0 ? null : SchedulingDepartmentId;
            for (var item = 0; item < sale.Length; item++)
            {
                lines.Add(new AmortizationLine(dossier, orderId, orderNumber, taskId, index % 4 + 1, scheduling, 1, $"V-{item:000}", sale[item], 1.5m + index + item, 2.35m + item));
            }

            if (index % 2 == 0)
            {
                for (var item = 0; item < rent.Length; item++)
                {
                    lines.Add(new AmortizationLine(dossier, orderId, orderNumber, taskId, index % 4 + 1, scheduling, 3, $"M-{item:000}", rent[item], 4m + item, 12.5m));
                }
            }
        }

        return lines;
    }
}
