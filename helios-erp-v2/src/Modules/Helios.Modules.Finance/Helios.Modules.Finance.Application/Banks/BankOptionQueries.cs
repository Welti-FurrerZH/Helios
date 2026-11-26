using FluentResults;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Banks;

// ---------------------------------------------------------------------------
// Banken für andere Masken (Auswahllisten)
// ---------------------------------------------------------------------------

/// <summary>
/// Eintrag der Auswahlliste «Bank», wie andere Masken (Kunde) ihn lesen. Er enthält bewusst
/// keine Kontoangaben (Kontonummer, IBAN, QR-IBAN, Postkonto): die Liste ist für jeden
/// angemeldeten Benutzer lesbar.
/// </summary>
/// <param name="Label">Anzeige-Bezeichnung: Name und Kurzangabe, z. B. «Zürcher Kantonalbank · Zürich · CHF».</param>
/// <param name="Name">Name der Bank.</param>
/// <param name="Hint">
/// Kurzangabe, die gleich benannte Banken unterscheidet: Ort und ISO-Code der Währung des
/// Kontos; leer, wenn beides fehlt.
/// </param>
public sealed record BankOptionDto(Guid Id, string Label, string Name, string Hint);

/// <summary>
/// Die Bankverbindungen für die Auswahllisten anderer Masken (Altsystem: <c>usp_COMM_GetBank</c>
/// im Context «Customer»), sortiert wie die Liste der Maske «Bank» nach Name und Ort.
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Bank»:
/// wer Kunden bearbeitet, muss die Bank wählen können, ohne die Kontoangaben zu sehen.
/// </remarks>
public sealed record ListBankOptions : IQuery<IReadOnlyList<BankOptionDto>>;

public sealed class ListBankOptionsHandler(
    IBankRepository repository,
    ICurrencyDefinitionRepository currencies,
    ICurrentUser currentUser)
    : IQueryHandler<ListBankOptions, IReadOnlyList<BankOptionDto>>
{
    public async Task<Result<IReadOnlyList<BankOptionDto>>> Handle(ListBankOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<BankOptionDto>>(new UnauthorizedError());
        }

        var banks = await repository.ListAsync(cancellationToken);

        var isoCodeById = new Dictionary<CurrencyDefinitionId, string>();
        if (banks.Any(bank => bank.CurrencyId is not null))
        {
            foreach (var currency in await currencies.ListAsync(cancellationToken))
            {
                isoCodeById[currency.Id] = currency.IsoCode;
            }
        }

        IReadOnlyList<BankOptionDto> result = banks
            .OrderBy(bank => bank.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(bank => bank.City, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(bank => bank.Id.Value)
            .Select(bank => ToOption(
                bank,
                bank.CurrencyId is { } currencyId ? isoCodeById.GetValueOrDefault(currencyId) : null))
            .ToList();

        return Result.Ok(result);
    }

    private static BankOptionDto ToOption(Bank bank, string? currencyIsoCode)
    {
        var hint = Join(bank.City, currencyIsoCode ?? string.Empty);
        return new BankOptionDto(bank.Id.Value, Join(bank.Name, hint), bank.Name, hint);
    }

    private static string Join(params string[] parts) =>
        string.Join(" · ", parts.Where(part => part.Length > 0));
}
