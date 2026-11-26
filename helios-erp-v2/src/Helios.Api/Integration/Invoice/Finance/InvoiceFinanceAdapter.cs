using Helios.Modules.Finance.Application.Banks;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Finance.Application.LedgerAccounts;
using Helios.Modules.Finance.Application.Vat;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Invoice.Finance;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceFinance"/> (P-R6, Rechnung → Finanzen; Entwurf Rechnung 6.1):
/// Währung und Kurs (<see cref="ListCurrencyOptions"/>, <see cref="GetExchangeRate"/>), MwSt.-Sätze am
/// Stichtag (<see cref="ListVatRatesOn"/>), Buchungskonten (<see cref="ListLedgerAccountOptions"/>)
/// und die Bank der Rechnung (<see cref="GetInvoiceBank"/>, <see cref="GetBankPaymentProfile"/>;
/// VR-1). Eine Fachregel enthält er nicht: Welcher Kurs und welcher Satz am Stichtag gelten und
/// welche Bank die Vorgabe ist, entscheiden die Finanzen.
/// </summary>
/// <remarks>
/// Was es nicht gibt (unbekannte Währung, unbekannte Bank), ist <c>null</c>. Jeder andere Fehler ist
/// unerwartet und bricht mit einer Ausnahme ab, weil der Port kein <c>Result</c> kennt. Kontoangaben
/// erscheinen in keiner Meldung.
/// </remarks>
internal sealed class InvoiceFinanceAdapter(ISender sender) : IInvoiceFinance
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<InvoiceCurrency?> GetBaseCurrencyAsync(CancellationToken cancellationToken)
    {
        var options = await sender.Send(new ListCurrencyOptions(), cancellationToken);
        if (options.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(ListCurrencyOptions), options);
        }

        var home = options.Value.FirstOrDefault(option => option.IsBaseCurrency);
        return home is null ? null : new InvoiceCurrency(home.Id, home.IsoCode, home.IsBaseCurrency);
    }

    /// <inheritdoc />
    public async Task<InvoiceRate?> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken)
    {
        if (currencyId == Guid.Empty)
        {
            return null;
        }

        var rate = await sender.Send(new GetExchangeRate(currencyId, date), cancellationToken);
        if (rate.IsSuccess)
        {
            var found = rate.Value;
            return new InvoiceRate(found.CurrencyId, found.IsoCode, found.IsBaseCurrency, found.Rate, found.Found);
        }

        return rate.HasError<NotFoundError>()
            ? null
            : throw InvoiceIntegrationFailure.Of(nameof(GetExchangeRate), rate);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceVatRate>> ListVatRatesAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var rates = await sender.Send(new ListVatRatesOn(date), cancellationToken);
        if (rates.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(ListVatRatesOn), rates);
        }

        return rates.Value
            .Select(rate => new InvoiceVatRate(rate.VatCodeId, rate.Name, rate.VatKey, rate.HasRate ? rate.Percentage : null))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceLedgerAccount>> GetLedgerAccountsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = InvoiceIntegrationIds.Clean(ids).ToHashSet();
        if (wanted.Count == 0)
        {
            return [];
        }

        // Die Auswahl der Konten ist klein und kommt in einem Aufruf; der Adapter gibt die verlangten weiter.
        var accounts = await sender.Send(new ListLedgerAccountOptions(), cancellationToken);
        if (accounts.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(ListLedgerAccountOptions), accounts);
        }

        return accounts.Value
            .Where(account => wanted.Contains(account.Id))
            .Select(account => new InvoiceLedgerAccount(account.Id, account.AccountNumber, account.Description, account.TypeNumber))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<Guid?> GetDefaultBankAsync(Guid? currencyId, CancellationToken cancellationToken)
    {
        var bank = await sender.Send(new GetInvoiceBank(currencyId), cancellationToken);
        return bank.IsFailed
            ? throw InvoiceIntegrationFailure.Of(nameof(GetInvoiceBank), bank)
            : bank.Value;
    }

    /// <inheritdoc />
    public async Task<InvoiceBankProfile?> GetBankPaymentProfileAsync(Guid bankId, CancellationToken cancellationToken)
    {
        if (bankId == Guid.Empty)
        {
            return null;
        }

        var profile = await sender.Send(new GetBankPaymentProfile(bankId), cancellationToken);
        if (profile.IsSuccess)
        {
            var bank = profile.Value;
            return new InvoiceBankProfile(
                bank.Id,
                bank.Name,
                bank.Iban,
                bank.QrIban,
                bank.ReferenceCustomerId,
                bank.EsrCustomerId,
                bank.ReferenceGroupSize,
                bank.CurrencyId,
                bank.CurrencyIsoCode,
                bank.IsDeleted);
        }

        return profile.HasError<NotFoundError>()
            ? null
            : throw InvoiceIntegrationFailure.Of(nameof(GetBankPaymentProfile), profile);
    }
}
