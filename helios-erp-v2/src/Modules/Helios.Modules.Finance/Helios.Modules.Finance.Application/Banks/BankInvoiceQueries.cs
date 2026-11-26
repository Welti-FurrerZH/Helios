using System.Text;
using FluentResults;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Banks;

// ---------------------------------------------------------------------------
// Bank für die Rechnung (Entwurf Rechnung 6.3, VR-1; Reg. C-012)
// ---------------------------------------------------------------------------
// Ohne Route, nur über ISender (Adapter der Rechnung). Die Auswahlliste «Bank» trägt bewusst keine
// Kontoangaben; Zahlteil und Druck der Rechnung brauchen sie. Beide Abfragen verlangen nur eine
// Anmeldung: Wer eine Rechnung druckt, braucht das Recht der Maske «Bank» nicht.

/// <summary>
/// Kontoangaben einer Bank für Zahlteil und Druck der Rechnung. Die Textform nennt nur Id und Namen:
/// Kontoangaben gehören nicht in Protokolle.
/// </summary>
/// <param name="Id">Id der Bank.</param>
/// <param name="Name">Name der Bank.</param>
/// <param name="AccountHolder">Kontoinhaber.</param>
/// <param name="Iban">IBAN ohne Leerzeichen.</param>
/// <param name="QrIban">QR-IBAN ohne Leerzeichen.</param>
/// <param name="Bic">BIC ohne Leerzeichen.</param>
/// <param name="ReferenceCustomerId">Kundenkennung am Anfang der Zahlungsreferenz.</param>
/// <param name="UseQrReference"><c>true</c>: QR-Referenz; <c>false</c>: Creditor Reference (SCOR).</param>
/// <param name="PostalAccountNumber">Postkonto-Nummer des früheren Einzahlungsscheins.</param>
/// <param name="EsrCustomerId">BESR-ID.</param>
/// <param name="ReferenceGroupSize">Anzahl Ziffern je Gruppe beim Druck der Referenz.</param>
/// <param name="CurrencyId">Währung des Kontos; leer = für jede Währung.</param>
/// <param name="CurrencyIsoCode">ISO-Code der Währung; leer ohne Währung oder wenn sie gelöscht wurde.</param>
/// <param name="IsInvoiceDefault">«Vorgabe für Rechnungen».</param>
/// <param name="IsDeleted">Gelöscht (Vertrag K-4). Die Abfrage liefert nur nicht gelöschte Banken.</param>
public sealed record BankPaymentProfileDto(
    Guid Id,
    string Name,
    string AccountHolder,
    string Iban,
    string QrIban,
    string Bic,
    string ReferenceCustomerId,
    bool UseQrReference,
    string PostalAccountNumber,
    int? EsrCustomerId,
    int? ReferenceGroupSize,
    Guid? CurrencyId,
    string CurrencyIsoCode,
    bool IsInvoiceDefault,
    bool IsDeleted)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id).Append(", Name = ").Append(Name);
        return true;
    }
}

/// <summary>Die Kontoangaben einer Bank für die Rechnung (VR-1). Unbekannte oder gelöschte Bank: <c>NotFoundError</c>.</summary>
public sealed record GetBankPaymentProfile(Guid BankId) : IQuery<BankPaymentProfileDto>;

public sealed class GetBankPaymentProfileHandler(
    IBankRepository repository,
    ICurrencyDefinitionRepository currencies,
    ICurrentUser currentUser)
    : IQueryHandler<GetBankPaymentProfile, BankPaymentProfileDto>
{
    public async Task<Result<BankPaymentProfileDto>> Handle(GetBankPaymentProfile query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<BankPaymentProfileDto>(new UnauthorizedError());
        }

        var bank = query.BankId == Guid.Empty
            ? null
            : await repository.GetByIdAsync(BankId.From(query.BankId), cancellationToken);
        if (bank is null)
        {
            return Result.Fail<BankPaymentProfileDto>(BankSupport.BankNotFound(query.BankId));
        }

        var currency = bank.CurrencyId is { } currencyId
            ? await currencies.GetByIdAsync(currencyId, cancellationToken)
            : null;

        return Result.Ok(new BankPaymentProfileDto(
            bank.Id.Value,
            bank.Name,
            bank.AccountHolder,
            bank.Iban,
            bank.QrIban,
            bank.Bic,
            bank.ReferenceCustomerId,
            bank.UseQrReference,
            bank.PostalAccountNumber,
            bank.EsrCustomerId,
            bank.ReferenceGroupSize,
            bank.CurrencyId?.Value,
            currency?.IsoCode ?? string.Empty,
            bank.IsInvoiceDefault,
            bank.IsDeleted));
    }
}

/// <summary>
/// Die Bank, die eine Rechnung in dieser Währung vorschlägt (R-06, Reg. C-012): die als «Vorgabe für
/// Rechnungen» bezeichnete Bank mit der Währung der Rechnung, sonst jene ohne Währung. Trägt keine
/// wählbare Bank das Kennzeichen, gilt die einzige wählbare Bank (Währung leer oder gleich); bei
/// mehreren bleibt der Vorschlag leer und der Benutzer wählt. Ohne <paramref name="CurrencyId"/>
/// zählen nur Banken ohne Währung.
/// </summary>
/// <remarks>
/// Berichtigt F-16: Das Original nimmt ohne Sortierung und ohne Löschfilter die erste Bank mit der
/// Währung des Kunden.
/// </remarks>
public sealed record GetInvoiceBank(Guid? CurrencyId) : IQuery<Guid?>;

public sealed class GetInvoiceBankHandler(IBankRepository repository, ICurrentUser currentUser)
    : IQueryHandler<GetInvoiceBank, Guid?>
{
    public async Task<Result<Guid?>> Handle(GetInvoiceBank query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<Guid?>(new UnauthorizedError());
        }

        CurrencyDefinitionId? wanted = query.CurrencyId is { } currencyId && currencyId != Guid.Empty
            ? CurrencyDefinitionId.From(currencyId)
            : null;

        var banks = await repository.ListAsync(cancellationToken);
        return Result.Ok(Choose(banks, wanted));
    }

    /// <summary>Die Auswahl nach R-06; rein, damit sie sich ohne Speicher prüfen lässt.</summary>
    internal static Guid? Choose(IReadOnlyList<Bank> banks, CurrencyDefinitionId? currencyId)
    {
        // Wählbar: Währung leer oder die der Rechnung (Filter der Auswahl im Original, XI:592).
        var selectable = banks
            .Where(bank => !bank.IsDeleted && (bank.CurrencyId is null || bank.CurrencyId == currencyId))
            .OrderBy(bank => bank.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(bank => bank.Id.Value)
            .ToList();

        var marked = selectable.Where(bank => bank.IsInvoiceDefault).ToList();
        var sameCurrency = currencyId is null ? null : marked.FirstOrDefault(bank => bank.CurrencyId == currencyId);
        if (sameCurrency is not null)
        {
            return sameCurrency.Id.Value;
        }

        var withoutCurrency = marked.FirstOrDefault(bank => bank.CurrencyId is null);
        if (withoutCurrency is not null)
        {
            return withoutCurrency.Id.Value;
        }

        return selectable.Count == 1 ? selectable[0].Id.Value : null;
    }
}
