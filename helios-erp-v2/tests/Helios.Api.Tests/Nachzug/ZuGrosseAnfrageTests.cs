using FluentAssertions;
using Helios.Shared.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Helios.Api.Tests.Nachzug;

/// <summary>
/// Nachzug W6b (Abgleich N2S, K1): Eine zu grosse Anfrage, die der Server erst beim Lesen des Körpers erkennt
/// (<see cref="BadHttpRequestException"/>), antwortet auf allen Routen mit ihrem Status (413) statt 500, zum Beispiel beim
/// Bild eines Kundenartikels oder beim Logo einer Drucklayoutvorlage. Alle übrigen Ausnahmen bleiben 500.
/// </summary>
public sealed class ZuGrosseAnfrageTests
{
    [Fact]
    public void Zu_grosse_Anfrage_behaelt_ihren_Status_andere_Ausnahmen_bleiben_500()
    {
        var services = new ServiceCollection();
        services.AddHeliosApi();
        using var provider = services.BuildServiceProvider();
        var selector = provider.GetRequiredService<IOptions<ExceptionHandlerOptions>>().Value.StatusCodeSelector;

        selector.Should().NotBeNull();
        selector!(new BadHttpRequestException("Zu gross", StatusCodes.Status413PayloadTooLarge)).Should().Be(StatusCodes.Status413PayloadTooLarge);
        selector(new InvalidOperationException("Fehler")).Should().Be(StatusCodes.Status500InternalServerError);
    }
}
