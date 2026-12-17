using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using NSubstitute;
using static Helios.Api.Tests.Integration.Warehouse.Wms.Portal.PortalHttpSamples;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Portal;

/// <summary>
/// Dateien im Portal über HTTP (Abgleich T4): Grenzen nach <c>MaxUploadMegabytes</c> und <c>MaxRequestMegabytes</c> mit 413
/// (WR-P32, WR-P45, WR-P58, WR-P60), Bild als Multipart (WR-P32) und Dokumente zum Auftrag (WR-P45), Art jeweils an den
/// ersten Bytes erkannt, nicht an der Angabe des Browsers.
/// </summary>
public sealed class PortalUploadHttpTests
{
    private const int Megabyte = 1024 * 1024;

    private static readonly Guid PictureId = Guid.Parse("0190c000-0000-7000-8000-0000000000f1");

    private static string UploadTooLarge => PortalErrors.Code(PortalResultCodes.UploadTooLarge);

    /// <summary>Grenzen in MB: Datei (<c>MaxUploadMegabytes</c>) und Anfrage (<c>MaxRequestMegabytes</c>).</summary>
    private static Action<PortalSettings> Limits(int upload, int request) => settings =>
    {
        settings.MaxUploadMegabytes = upload;
        settings.MaxRequestMegabytes = request;
    };

    private static string UploadType => PortalErrors.Code(PortalResultCodes.UploadType);

    /// <summary>
    /// Problem-Antwort «zu gross» (Code <c>upload_too_large</c>) mit Titel und Regel nach der Grenze: ganze Anfrage (Filter,
    /// WR-P60) oder einzelne Datei (WR-P45). Der Körper wird nur einmal gelesen.
    /// </summary>
    private static async Task ShouldBeTooLargeAsync(HttpResponseMessage response, bool wholeRequest)
    {
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        problem.GetProperty("code").GetString().Should().Be(UploadTooLarge);
        problem.GetProperty("title").GetString().Should().Be(wholeRequest ? "Die Anfrage ist zu gross." : "Die Datei ist zu gross.");
        problem.GetProperty("errors")[0].GetProperty("rule").GetString().Should().Be(wholeRequest ? PortalErrors.RequestSizeRule : "WR-P45");
    }

    [Fact]
    public async Task Ein_Bild_ueber_MaxUploadMegabytes_ergibt_413_ohne_Aufruf_von_Teil_1()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 3));
        host.SignIn(PortalFunctions.ItemsEdit);
        var item = host.ItemOfClient();

        using var form = PictureForm(Jpeg(Megabyte + 1));
        var response = await host.Client().PostAsync($"api/portal/v1/items/{item.Id.Value}/pictures", form);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        await ShouldBeTooLargeAsync(response, wholeRequest: false);
        await host.Catalog.DidNotReceiveWithAnyArgs().AddPictureAsync(default, default, default!, default);
    }

    [Fact]
    public async Task Ein_Bild_genau_an_der_Grenze_wird_angenommen()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 2));
        host.SignIn(PortalFunctions.ItemsEdit);
        var item = host.ItemOfClient();
        host.Catalog.AddPictureAsync(PortalHttpHost.ClientId, item.Id.Value, Arg.Any<WmsPictureUpload>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(PictureId));

        using var form = PictureForm(Jpeg(Megabyte));
        var response = await host.Client().PostAsync($"api/portal/v1/items/{item.Id.Value}/pictures", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Ein_Bildformular_ueber_MaxRequestMegabytes_ergibt_413_auch_wenn_das_Bild_selbst_erlaubt_ist()
    {
        // MaxRequestMegabytes darf gleich MaxUploadMegabytes sein (PortalSettingsReader); die Beschreibung macht die Anfrage grösser.
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 1));
        host.SignIn(PortalFunctions.ItemsEdit);
        var item = host.ItemOfClient();
        host.Catalog.AddPictureAsync(PortalHttpHost.ClientId, item.Id.Value, Arg.Any<WmsPictureUpload>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(PictureId));

        using var form = PictureForm(Jpeg(Megabyte * 3 / 4), description: new string('x', Megabyte / 2));
        var response = await host.Client().PostAsync($"api/portal/v1/items/{item.Id.Value}/pictures", form);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        await ShouldBeTooLargeAsync(response, wholeRequest: true);
        await host.Catalog.DidNotReceiveWithAnyArgs().AddPictureAsync(default, default, default!, default);
    }

    [Fact]
    public async Task Ein_Dokument_ueber_MaxUploadMegabytes_ergibt_413_ohne_Auftrag()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 3));
        host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();

        using var request = CreateOrder(OrderInput(OrderDocument(Pdf(Megabyte + 1))), Guid.NewGuid());
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        await ShouldBeTooLargeAsync(response, wholeRequest: false);
        await host.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
        await host.UnitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Eine_Auftragsanfrage_ueber_MaxRequestMegabytes_ergibt_413_auch_wenn_jedes_Dokument_erlaubt_ist()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 2));
        host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();
        var document = OrderDocument(Pdf(Megabyte * 9 / 10));

        using var request = CreateOrder(OrderInput(document, document, document), Guid.NewGuid());
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        await ShouldBeTooLargeAsync(response, wholeRequest: true);
        await host.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task MaxRequestMegabytes_ueber_25_MB_hebt_die_Grenze_der_Auftragsanfrage_an()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 10, request: 40));
        host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();
        var document = OrderDocument(Pdf(Megabyte * 9));

        using var request = CreateOrder(OrderInput(document, document, document), Guid.NewGuid());
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created, "drei Dokumente zu 9 MB ergeben rund 36 MB Base64: über 25 MB, unter der Einstellung 40 MB");
    }

    [Fact]
    public async Task Ein_Dokument_ueber_MaxUploadMegabytes_ergibt_auch_beim_Aendern_413()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 3));
        host.SignIn(PortalFunctions.OrdersEdit);
        host.Orders.GetAsync(PortalHttpHost.ClientId, OrderId, Arg.Any<CancellationToken>()).Returns(OrderView());

        using var request = UpdateOrder(OrderInput(OrderDocument(Pdf(Megabyte + 1))), Guid.NewGuid());
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        await ShouldBeTooLargeAsync(response, wholeRequest: false);
        await host.Intake.DidNotReceiveWithAnyArgs().UpdateAsync(default, default, default, default!, default!, default);
    }

    [Fact]
    public async Task Eine_Aenderung_ueber_MaxRequestMegabytes_ergibt_413_ohne_Teil_1()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 2));
        host.SignIn(PortalFunctions.OrdersEdit);
        var document = OrderDocument(Pdf(Megabyte * 9 / 10));

        using var request = UpdateOrder(OrderInput(document, document, document), Guid.NewGuid());
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        await ShouldBeTooLargeAsync(response, wholeRequest: true);
        await host.Orders.DidNotReceiveWithAnyArgs().GetAsync(default, default, default);
    }

    [Fact]
    public async Task Eine_Auftragsanfrage_ohne_Laengenangabe_ueber_MaxRequestMegabytes_ergibt_413()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 2));
        host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();
        var document = OrderDocument(Pdf(Megabyte * 9 / 10));

        using var request = CreateOrder(OrderInput(document, document, document), Guid.NewGuid());
        request.Headers.TransferEncodingChunked = true;
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge, "auch ohne Content-Length folgt 413 statt eines Serverfehlers");
        await ShouldBeTooLargeAsync(response, wholeRequest: true);
        await host.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Eine_Auftragsanfrage_ohne_Laengenangabe_innerhalb_der_Grenze_wird_vollstaendig_gelesen()
    {
        await using var host = await PortalHttpHost.StartAsync(Limits(upload: 1, request: 2));
        host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();
        WmsPortalOrderInput? received = null;
        host.Intake.CreateAsync(PortalHttpHost.ClientId, Arg.Do<WmsPortalOrderInput>(input => received = input), Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(SavedOrder()));
        var content = Pdf(Megabyte / 2);

        using var request = CreateOrder(OrderInput(OrderDocument(content)), Guid.NewGuid());
        request.Headers.TransferEncodingChunked = true;
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        received.Should().NotBeNull();
        received!.Documents.Should().ContainSingle().Which.Content.Should().Equal(content);
    }

    [Fact]
    public async Task Eine_Anfrage_ohne_Dateien_ueber_1_MB_ergibt_413()
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.AddressesEdit, PortalFunctions.AddressesRead);

        var response = await host.Client().PostAsJsonAsync("api/portal/v1/addresses", AddressInput(new string('x', Megabyte + 1)), Json);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge, "statt 500 aus dem Lesen des Körpers (WR-P58)");
        await ShouldBeTooLargeAsync(response, wholeRequest: true);
        host.Addresses.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Theory]
    [InlineData("jpeg", "image/png", "image/jpeg")]
    [InlineData("png", "image/jpeg", "image/png")]
    [InlineData("png", "application/octet-stream", "image/png")]
    public async Task Ein_Bild_wird_als_Multipart_angenommen_und_nach_den_ersten_Bytes_gespeichert(string kind, string declared, string stored)
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.ItemsEdit);
        var item = host.ItemOfClient();
        WmsPictureUpload? upload = null;
        host.Catalog.AddPictureAsync(PortalHttpHost.ClientId, item.Id.Value, Arg.Do<WmsPictureUpload>(value => upload = value), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(PictureId));
        var content = kind == "jpeg" ? Jpeg() : Png();

        using var form = PictureForm(content, "foto." + kind, declared, "Vorderseite");
        var response = await host.Client().PostAsync($"api/portal/v1/items/{item.Id.Value}/pictures", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().Be(new Uri($"https://{PortalHttpHost.PortalHost}/api/portal/v1/items/{item.Id.Value}/pictures/{PictureId}"));
        (await response.Content.ReadFromJsonAsync<PortalCreated>(Json)).Should().Be(new PortalCreated(PictureId));
        upload.Should().NotBeNull();
        upload!.ContentType.Should().Be(stored);
        upload.FileName.Should().Be("foto." + kind);
        upload.Description.Should().Be("Vorderseite");
        upload.Content.Should().Equal(content);
        await host.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("gif")]
    [InlineData("pdf")]
    [InlineData("zip")]
    public async Task Ein_Bild_anderer_Art_wird_mit_422_abgewiesen_auch_wenn_der_Browser_JPEG_angibt(string kind)
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.ItemsEdit);
        var item = host.ItemOfClient();
        var content = kind switch
        {
            "gif" => Gif(),
            "pdf" => Pdf(),
            _ => Zip(),
        };

        using var form = PictureForm(content, "foto.jpg", "image/jpeg");
        var response = await host.Client().PostAsync($"api/portal/v1/items/{item.Id.Value}/pictures", form);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.ProblemCodeAsync()).Should().Be(UploadType);
        await host.Catalog.DidNotReceiveWithAnyArgs().AddPictureAsync(default, default, default!, default);
        await host.UnitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Ein_Bildformular_ohne_Datei_ergibt_400_mit_Feld()
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.ItemsEdit);
        var item = host.ItemOfClient();

        using var form = new MultipartFormDataContent { { new StringContent("nur Text"), "description" } };
        var response = await host.Client().PostAsync($"api/portal/v1/items/{item.Id.Value}/pictures", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"property\":\"file\"");
        await host.Catalog.DidNotReceiveWithAnyArgs().AddPictureAsync(default, default, default!, default);
    }

    [Theory]
    [InlineData("pdf", "image/png", "application/pdf")]
    [InlineData("jpeg", "application/pdf", "image/jpeg")]
    [InlineData("png", "", "image/png")]
    public async Task Ein_Dokument_zum_Auftrag_wird_an_den_ersten_Bytes_erkannt(string kind, string declared, string stored)
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();
        WmsPortalOrderInput? received = null;
        host.Intake.CreateAsync(PortalHttpHost.ClientId, Arg.Do<WmsPortalOrderInput>(input => received = input), Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(SavedOrder()));
        var content = kind switch
        {
            "pdf" => Pdf(),
            "jpeg" => Jpeg(),
            _ => Png(),
        };

        using var request = CreateOrder(OrderInput(OrderDocument(content, "anhang." + kind, declared)), Guid.NewGuid());
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        received.Should().NotBeNull();
        received!.Documents.Should().ContainSingle();
        received.Documents[0].ContentType.Should().Be(stored);
        received.Documents[0].FileName.Should().Be("anhang." + kind);
        received.Documents[0].Content.Should().Equal(content);
    }

    [Theory]
    [InlineData("zip")]
    [InlineData("gif")]
    public async Task Ein_Dokument_anderer_Art_wird_mit_422_abgewiesen(string kind)
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();

        using var request = CreateOrder(OrderInput(OrderDocument(kind == "zip" ? Zip() : Gif(), "anhang.pdf", "application/pdf")), Guid.NewGuid());
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.ProblemCodeAsync()).Should().Be(UploadType);
        await host.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
        host.Notifications.DidNotReceiveWithAnyArgs().Add(default!);
    }
}
