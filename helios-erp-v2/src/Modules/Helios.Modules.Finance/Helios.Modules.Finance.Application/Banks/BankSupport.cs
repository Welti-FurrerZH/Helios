using FluentResults;
using FluentValidation;
using FluentValidation.Results;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Banks;

internal static class BankSupport
{
    public const string CurrencyMissingMessage = "Die gewählte Währung ist nicht mehr vorhanden. Bitte eine andere Währung wählen.";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Bank wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError BankNotFound(Guid id) => new("Bank", id);

    /// <summary>
    /// Setzt das Kennzeichen «Vorgabe für Rechnungen» (Reg. C-012). Wird es gesetzt, verlieren es
    /// die anderen Banken mit derselben Währung des Kontos (auch «ohne Währung» ist eine solche
    /// Gruppe): Je Währung gibt es höchstens eine Vorgabe.
    /// </summary>
    public static async Task ApplyInvoiceDefaultAsync(
        IBankRepository repository,
        Bank bank,
        bool isInvoiceDefault,
        CancellationToken cancellationToken)
    {
        if (isInvoiceDefault)
        {
            foreach (var other in await repository.ListAsync(cancellationToken).ConfigureAwait(false))
            {
                if (other.Id != bank.Id && other.IsInvoiceDefault && other.CurrencyId == bank.CurrencyId)
                {
                    other.SetInvoiceDefault(false);
                    repository.Update(other);
                }
            }
        }

        bank.SetInvoiceDefault(isInvoiceDefault);
    }

    /// <summary>
    /// Die gewählte Währung muss es geben und sie darf nicht gelöscht sein. Ohne Währung
    /// gilt das Konto für jede Währung, dann gibt es nichts zu prüfen.
    /// </summary>
    public static async Task<ValidationError?> FindCurrencyErrorAsync(
        ICurrencyDefinitionRepository currencies,
        BankDetails details,
        CancellationToken cancellationToken)
    {
        if (details.CurrencyId is not { IsEmpty: false } currencyId)
        {
            return null;
        }

        return await currencies.ExistsAsync(currencyId, cancellationToken)
            ? null
            : new ValidationError(nameof(BankInput.CurrencyId), CurrencyMissingMessage);
    }

    /// <summary>
    /// Prüft die Angaben mit den Regeln der Domäne und meldet jeden Verstoss beim
    /// betroffenen Feld. Die Meldungen enthalten keine Kontonummern; der eingegebene Wert
    /// wird nicht an den Fehler gehängt.
    /// </summary>
    public static void ApplyBankRules<T>(this AbstractValidator<T> validator, Func<T, BankInput?> input)
    {
        validator.RuleFor(command => command).Custom((command, context) =>
        {
            var bank = input(command);
            if (bank is null)
            {
                context.AddFailure(new ValidationFailure("Bank", "Die Angaben der Bank fehlen."));
                return;
            }

            foreach (var violation in BankRules.Check(bank.ToDetails()))
            {
                context.AddFailure(new ValidationFailure(violation.Property, violation.Message));
            }
        });
    }
}
