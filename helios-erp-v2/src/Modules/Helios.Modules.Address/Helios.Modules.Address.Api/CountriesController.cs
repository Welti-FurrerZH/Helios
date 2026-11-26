using Helios.Modules.Address.Application.Countries;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Address.Api;

/// <summary>
/// Länder als Auswahlliste für andere Masken (Firma, Adresse, Lager, Mitarbeiter, Zoll).
/// Nur lesend: Das Altsystem hatte keine Pflegemaske, Länder kommen über die Datenübernahme.
/// Verlangt nur eine Anmeldung.
/// </summary>
[Route("api/v1/address/countries")]
public sealed class CountriesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Stammdaten.</summary>
    private const string CountryByIdRoute = "Countries.GetById";

    /// <summary>Die Länder, sortiert nach dem Namen in der verlangten Sprache.</summary>
    /// <param name="language">Sprache für <c>name</c> und die Sortierung (de, fr, it, en); ohne Angabe Deutsch.</param>
    /// <param name="includeDeleted">Auch gelöschte Länder liefern, um bestehende Verweise anzuzeigen.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CountryOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] string? language,
        [FromQuery] bool includeDeleted,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCountryOptions(language, includeDeleted), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Land anhand seiner Id; auch ein gelöschtes (<c>isDeleted</c>).</summary>
    [HttpGet("{id:guid}", Name = CountryByIdRoute)]
    [ProducesResponseType<CountryOptionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCountryOption(id, language), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
