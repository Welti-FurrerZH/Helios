using System.Globalization;
using FluentResults;
using Helios.Modules.Address.Domain.Countries;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Application.Countries;

// Lesezugriff für andere Masken und Module (Firma, Adresse, Lager, Mitarbeiter, Zoll, Dokumente):
//
//   var result = await sender.Send(new ListCountryOptions("fr"), cancellationToken);
//   var name   = result.Value[0].Name;                      // in der verlangten Sprache
//   var german = result.Value[0].NameIn(LanguageCode.De);
//
// Im Altsystem laden dreizehn Masken die Länder über usp_COMM_GetCountry, ohne eigenes Recht.
// Die Abfragen hier verlangen deshalb nur eine Anmeldung.

/// <summary>
/// Die Länder des Mandanten für Auswahllisten und Dokumente, sortiert nach dem Namen
/// (Altsystem: <c>usp_COMM_GetCountry</c>, <c>ORDER BY strCountryName</c>).
/// </summary>
/// <param name="Language">
/// Sprache für <see cref="CountryOptionDto.Name"/> und die Sortierung: <c>de</c>, <c>fr</c>,
/// <c>it</c> oder <c>en</c>. Ohne Angabe Deutsch.
/// </param>
/// <param name="IncludeDeleted">
/// Auch gelöschte Länder liefern. Nötig, wo bestehende Verweise aufgelöst werden: Eine Adresse
/// behält ihr Land, auch wenn dieses gelöscht ist (im Altsystem ebenso).
/// </param>
public sealed record ListCountryOptions(string? Language = null, bool IncludeDeleted = false)
    : IQuery<IReadOnlyList<CountryOptionDto>>;

public sealed class ListCountryOptionsHandler(
    ICountryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListCountryOptions, IReadOnlyList<CountryOptionDto>>
{
    public async Task<Result<IReadOnlyList<CountryOptionDto>>> Handle(ListCountryOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<CountryOptionDto>>(new UnauthorizedError());
        }

        if (!CountrySupport.TryReadLanguage(query.Language, out var language))
        {
            return Result.Fail<IReadOnlyList<CountryOptionDto>>(CountrySupport.UnknownLanguage(query.Language));
        }

        var countries = query.IncludeDeleted
            ? await repository.ListIncludingDeletedAsync(cancellationToken)
            : await repository.ListAsync(cancellationToken);

        // Sortiert wird nach den Regeln der verlangten Sprache, damit «Österreich» bei «O» steht.
        var byName = StringComparer.Create(CultureInfo.GetCultureInfo(language.CultureName), ignoreCase: true);

        IReadOnlyList<CountryOptionDto> result = countries
            .OrderBy(country => country.NameIn(language), byName)
            .ThenBy(country => country.IsoAlpha2, StringComparer.Ordinal)
            .ThenBy(country => country.CreatedAt)
            .Select(country => country.ToOptionDto(language))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Ein Land anhand seiner Id, auch wenn es inzwischen gelöscht ist
/// (<see cref="CountryOptionDto.IsDeleted"/>): Alte Dokumente und Adressen zeigen es weiterhin.
/// </summary>
/// <param name="Language">Sprache für <see cref="CountryOptionDto.Name"/>; ohne Angabe Deutsch.</param>
public sealed record GetCountryOption(Guid Id, string? Language = null) : IQuery<CountryOptionDto>;

public sealed class GetCountryOptionHandler(
    ICountryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetCountryOption, CountryOptionDto>
{
    public async Task<Result<CountryOptionDto>> Handle(GetCountryOption query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<CountryOptionDto>(new UnauthorizedError());
        }

        if (!CountrySupport.TryReadLanguage(query.Language, out var language))
        {
            return Result.Fail<CountryOptionDto>(CountrySupport.UnknownLanguage(query.Language));
        }

        var country = await repository.FindIncludingDeletedAsync(CountryId.From(query.Id), cancellationToken);

        return country is null
            ? Result.Fail<CountryOptionDto>(new NotFoundError("Land", query.Id))
            : Result.Ok(country.ToOptionDto(language));
    }
}

internal static class CountrySupport
{
    /// <summary>Keine Angabe heisst Deutsch; eine unbekannte Sprache wird abgelehnt statt stillschweigend ersetzt.</summary>
    public static bool TryReadLanguage(string? value, out LanguageCode language)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            language = LanguageCode.Default;
            return true;
        }

        return LanguageCode.TryParse(value, out language);
    }

    public static ValidationError UnknownLanguage(string? value) =>
        new("language", "Die Sprache muss de, fr, it oder en sein.", value, ErrorCodes.Validation.InvalidFormat);
}
