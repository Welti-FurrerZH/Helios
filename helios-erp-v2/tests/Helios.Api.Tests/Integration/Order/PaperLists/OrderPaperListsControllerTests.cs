using System.ComponentModel;
using System.Text.Json;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Api;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Application.Papers;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.PaperLists;

/// <summary>
/// Nachprüfung W4, Paket PL: Die Rümpfe der Maske kommen so an, wie die Oberfläche sie sendet
/// (<c>web/src/features/order/papers/paperListApi.ts</c>). «Speichern» nennt die Ansicht als Zahl
/// (1 = Bereitstellen, 2 = Standort); der Vertrag lässt auch den Namen zu. Gelesen wird mit den
/// Optionen des Hosts (<c>AddControllers()</c> ohne Anpassung). Ersetzt ist nur <see cref="ISender"/>;
/// alle Werte sind erfunden.
/// </summary>
public sealed class OrderPaperListsControllerTests
{
    private static readonly Guid TaskA = Guid.Parse("7d7d0000-0000-4000-8000-0000000000f1");
    private static readonly Guid TaskB = Guid.Parse("7d7d0000-0000-4000-8000-0000000000f2");
    private static readonly Guid LocationId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000c7");

    /// <summary>Die Optionen des Hosts für JSON-Körper.</summary>
    private static readonly JsonSerializerOptions HostJson = new JsonOptions().JsonSerializerOptions;

    private readonly ISender _sender = Substitute.For<ISender>();

    public OrderPaperListsControllerTests()
    {
        _sender.Send(Arg.Any<SaveMaterialSlipTasks>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new MaterialSlipSaveResult(1, 0, [])));
        var pdf = new OrderPaperPdf([0x25, 0x50, 0x44, 0x46], "Lieferscheine-01.12.2026.pdf", 2, ["305-00012-M2: Hinweis mit Umlaut ä"], ["KUNDE"]);
        _sender.Send(Arg.Any<PrintDeliveryNotes>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(pdf));
        _sender.Send(Arg.Any<PrintOrderSlips>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(pdf));
    }

    // ---- PUT material-slips: die Ansicht als Zahl und als Name ---------------------------------

    [Theory]
    [InlineData("1", MaterialSlipMode.Ready)]
    [InlineData("2", MaterialSlipMode.Location)]
    [InlineData("\"Ready\"", MaterialSlipMode.Ready)]
    [InlineData("\"Location\"", MaterialSlipMode.Location)]
    [InlineData("\"location\"", MaterialSlipMode.Location)]
    public void Speichern_liest_die_Ansicht_als_Zahl_und_als_Name(string mode, MaterialSlipMode expected)
    {
        var body = Body<SaveMaterialSlipTasksRequest>($$"""{"mode":{{mode}},"changes":[]}""");

        body.Mode.Should().Be(expected);
        body.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task Speichern_reicht_Ansicht_und_Zeilen_der_Oberflaeche_an_den_Befehl_weiter()
    {
        // Wie paperListApi.saveMaterialSlipTasks: { mode, changes: [{ taskId, markReady, locationId }] }.
        var ready = Body<SaveMaterialSlipTasksRequest>(
            $$"""{"mode":1,"changes":[{"taskId":"{{TaskA}}","markReady":true,"locationId":null}]}""");
        var location = Body<SaveMaterialSlipTasksRequest>(
            $$"""{"mode":2,"changes":[{"taskId":"{{TaskA}}","markReady":false,"locationId":"{{LocationId}}"},{"taskId":"{{TaskB}}","markReady":false,"locationId":null}]}""");

        var first = await Controller().SaveMaterialSlips(ready, CancellationToken.None);
        await Controller().SaveMaterialSlips(location, CancellationToken.None);

        first.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<MaterialSlipSaveResult>();
        await _sender.Received(1).Send(
            Arg.Is<SaveMaterialSlipTasks>(command => command.Mode == MaterialSlipMode.Ready
                && command.Changes.Count == 1
                && command.Changes[0] == new MaterialSlipTaskChange(TaskA, true, null)),
            Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(
            Arg.Is<SaveMaterialSlipTasks>(command => command.Mode == MaterialSlipMode.Location
                && command.Changes.Count == 2
                && command.Changes[0] == new MaterialSlipTaskChange(TaskA, false, LocationId)
                && command.Changes[1] == new MaterialSlipTaskChange(TaskB, false, null)),
            Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Eine Zahl ausserhalb der Ansichten und ein fehlendes Feld kommen bis zum Befehl; dort lehnt die
    /// Prüfung sie ab («Diese Ansicht gibt es nicht.»). Ein unbekannter Name scheitert schon beim Lesen
    /// (HTTP 400 des Hosts).
    /// </summary>
    [Fact]
    public async Task Speichern_mit_unbekannter_Ansicht_wird_abgelehnt()
    {
        var number = Body<SaveMaterialSlipTasksRequest>("""{"mode":3,"changes":[]}""");
        var missing = Body<SaveMaterialSlipTasksRequest>("""{"changes":[]}""");
        var withoutRows = Body<SaveMaterialSlipTasksRequest>("""{"mode":1}""");

        Rejected(number.Mode).Should().BeTrue();
        Rejected(missing.Mode).Should().BeTrue();
        Rejected(MaterialSlipMode.Ready).Should().BeFalse();
        Rejected(MaterialSlipMode.Location).Should().BeFalse();
        FluentActions.Invoking(() => Body<SaveMaterialSlipTasksRequest>("""{"mode":"Unsinn","changes":[]}"""))
            .Should().Throw<JsonException>();

        // Ohne Liste der Zeilen sendet der Controller eine leere Liste, keinen Nullwert.
        withoutRows.Changes.Should().BeNull();
        await Controller().SaveMaterialSlips(withoutRows, CancellationToken.None);
        await _sender.Received(1).Send(Arg.Is<SaveMaterialSlipTasks>(command => command.Changes.Count == 0), Arg.Any<CancellationToken>());

        static bool Rejected(MaterialSlipMode mode) =>
            new SaveMaterialSlipTasksValidator().Validate(new SaveMaterialSlipTasks(mode, [])).Errors
                .Any(error => error.ErrorMessage == "Diese Ansicht gibt es nicht.");
    }

    /// <summary>
    /// <c>GET material-slips?mode=2</c>: Die Oberfläche nennt die Ansicht auch in der Adresse als Zahl. Der
    /// Host bindet Aufzählungen aus der Adresse über deren <see cref="TypeConverter"/>.
    /// </summary>
    [Theory]
    [InlineData("1", MaterialSlipMode.Ready)]
    [InlineData("2", MaterialSlipMode.Location)]
    [InlineData("Location", MaterialSlipMode.Location)]
    public void Die_Liste_liest_die_Ansicht_aus_der_Adresse_als_Zahl_und_als_Name(string value, MaterialSlipMode expected)
    {
        var parameter = typeof(OrderPaperListsController).GetMethod(nameof(OrderPaperListsController.MaterialSlips))!
            .GetParameters().Should().ContainSingle(entry => entry.Name == "mode").Which;

        parameter.ParameterType.Should().Be<MaterialSlipMode>();
        Convert.ToInt32(parameter.DefaultValue, System.Globalization.CultureInfo.InvariantCulture)
            .Should().Be((int)MaterialSlipMode.Ready, "ohne Angabe gilt die Ansicht Bereitstellen");
        TypeDescriptor.GetConverter(typeof(MaterialSlipMode)).ConvertFromInvariantString(value).Should().Be(expected);
    }

    // ---- POST …/preview und …/print: Rumpf { taskIds } -----------------------------------------

    [Fact]
    public async Task Vorschau_und_Druck_reichen_die_Etappen_in_der_Reihenfolge_der_Liste_weiter()
    {
        // Wie paperListApi.fetchPaperPrint: { taskIds }.
        var body = Body<PrintPaperTasksRequest>($$"""{"taskIds":["{{TaskB}}","{{TaskA}}"]}""");
        body.TaskIds.Should().Equal(TaskB, TaskA);

        await Controller().DeliveryNotesPreview(body, CancellationToken.None);
        await Controller().DeliveryNotesPrint(body, CancellationToken.None);
        await Controller().OrderSlipsPreview(body, CancellationToken.None);
        await Controller().OrderSlipsPrint(body, CancellationToken.None);

        await _sender.Received(1).Send(Arg.Is<PrintDeliveryNotes>(command => !command.MarkPrinted && command.TaskIds.SequenceEqual(new[] { TaskB, TaskA })), Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(Arg.Is<PrintDeliveryNotes>(command => command.MarkPrinted && command.TaskIds.SequenceEqual(new[] { TaskB, TaskA })), Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(Arg.Is<PrintOrderSlips>(command => !command.MarkPrinted && command.TaskIds.SequenceEqual(new[] { TaskB, TaskA })), Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(Arg.Is<PrintOrderSlips>(command => command.MarkPrinted && command.TaskIds.SequenceEqual(new[] { TaskB, TaskA })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_Etappen_im_Rumpf_geht_eine_leere_Auswahl_an_den_Befehl()
    {
        var body = Body<PrintPaperTasksRequest>("{}");

        await Controller().DeliveryNotesPreview(body, CancellationToken.None);

        body.TaskIds.Should().BeNull();
        await _sender.Received(1).Send(Arg.Is<PrintDeliveryNotes>(command => command.TaskIds.Count == 0), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Das_PDF_traegt_Hinweise_Platzhalter_und_Seitenzahl_in_den_Kopfzeilen()
    {
        var controller = Controller();

        var response = await controller.DeliveryNotesPrint(new PrintPaperTasksRequest([TaskA, TaskB]), CancellationToken.None);

        var file = response.Should().BeOfType<FileContentResult>().Which;
        file.ContentType.Should().Be("application/pdf");
        file.FileContents.Should().Equal(0x25, 0x50, 0x44, 0x46);
        var headers = controller.Response.Headers;
        headers[OrderPapersController.PageCountHeader].ToString().Should().Be("2");
        headers["Cache-Control"].ToString().Should().Be("no-store");
        headers["Content-Disposition"].ToString().Should().Contain("Lieferscheine-01.12.2026.pdf");
        var warnings = headers[OrderPapersController.WarningsHeader].ToString();
        warnings.Should().MatchRegex("^[\\x20-\\x7E]*$", "Kopfzeilen tragen nur ASCII");
        JsonSerializer.Deserialize<string[]>(warnings).Should().Equal("305-00012-M2: Hinweis mit Umlaut ä");
        JsonSerializer.Deserialize<string[]>(headers[OrderPapersController.UnresolvedHeader].ToString()).Should().Equal("KUNDE");
    }

    private OrderPaperListsController Controller() =>
        new(_sender) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

    private static T Body<T>(string json) => JsonSerializer.Deserialize<T>(json, HostJson)!;
}
