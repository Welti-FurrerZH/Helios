using System.Net.Http.Json;
using System.Text.Json;
using FluentResults;
using Helios.Modules.Warehouse.Api.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Portal;

/// <summary>Erfundene Eingaben und Dateien für die HTTP-Tests des Portals.</summary>
internal static class PortalHttpSamples
{
    public static readonly Guid OrderId = Guid.Parse("0190c000-0000-7000-8000-0000000000e1");
    public static readonly Guid TaskId = Guid.Parse("0190c000-0000-7000-8000-0000000000e2");

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Kopfzeile des Vorgangsschlüssels (WR-P42).</summary>
    public const string IdempotencyHeader = "Idempotency-Key";

    public static byte[] Jpeg(int length = 2_048) => File([0xFF, 0xD8, 0xFF, 0xE0], length);

    public static byte[] Png(int length = 2_048) => File([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], length);

    public static byte[] Gif(int length = 2_048) => File("GIF89a"u8.ToArray(), length);

    public static byte[] Pdf(int length = 2_048) => File("%PDF-1.7\n"u8.ToArray(), length);

    /// <summary>ZIP (z. B. ein Office-Dokument): weder PDF noch Bild.</summary>
    public static byte[] Zip(int length = 2_048) => File([0x50, 0x4B, 0x03, 0x04], length);

    public static PortalAddressData AddressInput(string name = "Muster AG") =>
        new(3, "MUS", name, string.Empty, "Bahnhofstrasse 1", string.Empty, string.Empty, "B1", "8001", "Zürich", null,
            "044 000 00 00", string.Empty, "info@example.ch", string.Empty);

    public static WmsPortalOrderInput OrderInput(params WmsPortalOrderDocument[] documents) =>
        new("Umzug Büro 3", new DateOnly(2026, 12, 17), 15, "REF-1", "KST-1", "Anna Muster", "044 000 00 00", string.Empty,
            "anna@example.ch", new DateOnly(2026, 12, 21), new TimeOnly(8, 0), "Zwölf Kisten", string.Empty, [], [], documents);

    public static WmsPortalOrderDocument OrderDocument(byte[] content, string fileName = "plan.pdf", string declaredType = "image/png") =>
        new("Plan", fileName, declaredType, content);

    public static WmsOrderRef SavedOrder(int taskStatus = 15) =>
        new(OrderId, TaskId, 3u, "300-00012", 1, 2_261_103_101L, null, null, "Umzug Büro 3", "anna@example.ch",
            new DateOnly(2026, 12, 21), taskStatus);

    /// <summary>Der gespeicherte Auftrag in der Lesesicht von Teil 1 (Status 15, änderbar).</summary>
    public static WmsPortalOrderView OrderView() =>
        new(OrderId, TaskId, 3u, "300-00012", 1, 1, "Umzug Büro 3", new DateOnly(2026, 12, 17), 15, false, null, 2_261_103_101L,
            "REF-1", "KST-1", "Anna Muster", "044 000 00 00", string.Empty, "anna@example.ch", new DateOnly(2026, 12, 21),
            new TimeOnly(8, 0), "Zwölf Kisten", string.Empty, PortalHttpHost.AccountId.Value, [], [], []);

    /// <summary>Teil 1 nimmt jeden Auftrag an (Ersatz-Port).</summary>
    public static void AcceptOrders(this PortalHttpHost host)
    {
        host.Replays.FindAsync(Arg.Any<PortalAccountId>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Guid?)null);
        host.Intake.CreateAsync(PortalHttpHost.ClientId, Arg.Any<WmsPortalOrderInput>(), Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(SavedOrder()));
    }

    /// <summary>Ein aktiver Kundenartikel des Lagerkunden in der Lesesicht von Teil 1.</summary>
    public static WmsItem ItemOfClient(this PortalHttpHost host)
    {
        var item = WmsItem.Create(
            WmsItemId.New(),
            new WmsItemData(new WmsClientId(PortalHttpHost.ClientId), "A-1", string.Empty, string.Empty, string.Empty, string.Empty, "Stuhl",
                string.Empty, null, null, null, null, 1, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, string.Empty, string.Empty, string.Empty,
                false, false, false, false, false, IsActive: true));
        host.Items.ListByIdsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(item.Id.Value)), Arg.Any<CancellationToken>())
            .Returns([item]);
        return item;
    }

    /// <summary>Anfrage <c>POST orders</c> mit Vorgangsschlüssel.</summary>
    public static HttpRequestMessage CreateOrder(WmsPortalOrderInput input, Guid? idempotencyKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/portal/v1/orders") { Content = JsonContent.Create(input, options: Json) };
        if (idempotencyKey is { } key)
        {
            request.Headers.TryAddWithoutValidation(IdempotencyHeader, key.ToString("D"));
        }

        return request;
    }

    /// <summary>Anfrage <c>PUT orders/{id}</c> mit Version und Vorgangsschlüssel.</summary>
    public static HttpRequestMessage UpdateOrder(WmsPortalOrderInput input, Guid idempotencyKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"api/portal/v1/orders/{OrderId}")
        {
            Content = JsonContent.Create(new UpdatePortalOrderRequest(3u, input), options: Json),
        };
        request.Headers.TryAddWithoutValidation(IdempotencyHeader, idempotencyKey.ToString("D"));
        return request;
    }

    /// <summary>Formular mit Bild (<c>file</c>) und Beschreibung, wie die Portal-Oberfläche es sendet.</summary>
    public static MultipartFormDataContent PictureForm(byte[] content, string fileName = "foto.jpg", string declaredType = "image/jpeg", string description = "Vorderseite")
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(declaredType);
        form.Add(file, "file", fileName);
        form.Add(new StringContent(description), "description");
        return form;
    }

    /// <summary>Code einer Problem-Antwort (<c>code</c>).</summary>
    public static async Task<string?> ProblemCodeAsync(this HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        return problem.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>
    /// Portal-Code des ersten Fehlers (<c>errors[0].rule</c>): bei 401, 403 und 404 steht er nur dort, weil der Fehlertyp den
    /// Code <c>helios.security.*</c> bzw. <c>helios.not_found</c> vorgibt (PortalErrors).
    /// </summary>
    public static async Task<string?> ProblemRuleAsync(this HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        return problem.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0
            && errors[0].TryGetProperty("rule", out var rule)
            ? rule.GetString()
            : null;
    }

    private static byte[] File(byte[] signature, int length)
    {
        var content = new byte[Math.Max(length, signature.Length)];
        signature.CopyTo(content, 0);
        for (var index = signature.Length; index < content.Length; index++)
        {
            content[index] = (byte)(index % 251);
        }

        return content;
    }
}
