using FluentResults;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Currencies;

// ---------------------------------------------------------------------------
// Währungen für andere Masken (Auswahllisten)
// ---------------------------------------------------------------------------

/// <summary>Eintrag der Auswahlliste «Währung», wie andere Masken (Kunde) ihn lesen.</summary>
/// <param name="Label">Anzeige-Bezeichnung: ISO-Code und Bezeichnung, z. B. «CHF – Schweizer Franken».</param>
/// <param name="IsoCode">ISO-4217-Code; darf leer sein.</param>
/// <param name="IsBaseCurrency">Kennzeichnet die Hauswährung (Vorgabe eines neuen Kunden).</param>
public sealed record CurrencyOptionDto(Guid Id, string Label, string IsoCode, bool IsBaseCurrency);

/// <summary>
/// Die Währungen für die Auswahllisten anderer Masken (Altsystem: <c>usp_COMM_GetCurrency</c>
/// im Context «Customer»), sortiert wie die Liste der Maske «Währung» nach Bezeichnung.
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Währung»:
/// wer Kunden bearbeitet, muss die Währungen wählen können, ohne sie verwalten zu dürfen.
/// Kurse und Gültigkeiten gehören nicht zur Auswahlliste.
/// </remarks>
public sealed record ListCurrencyOptions : IQuery<IReadOnlyList<CurrencyOptionDto>>;

public sealed class ListCurrencyOptionsHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListCurrencyOptions, IReadOnlyList<CurrencyOptionDto>>
{
    public async Task<Result<IReadOnlyList<CurrencyOptionDto>>> Handle(ListCurrencyOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<CurrencyOptionDto>>(new UnauthorizedError());
        }

        var currencies = await repository.ListAsync(cancellationToken);

        IReadOnlyList<CurrencyOptionDto> result = currencies
            .OrderBy(currency => currency.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(currency => currency.IsoCode, StringComparer.Ordinal)
            .Select(currency => new CurrencyOptionDto(
                currency.Id.Value,
                CurrencyOptionLabel.Of(currency),
                currency.IsoCode,
                currency.IsBaseCurrency))
            .ToList();

        return Result.Ok(result);
    }
}

internal static class CurrencyOptionLabel
{
    /// <summary>ISO-Code und Bezeichnung; fehlt eines von beiden, steht das andere allein.</summary>
    public static string Of(CurrencyDefinition currency) =>
        string.Join(" – ", new[] { currency.IsoCode, currency.Name }.Where(part => part.Length > 0));
}
