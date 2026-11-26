using FluentResults;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.LedgerAccounts;

internal static class LedgerAccountSupport
{
    public const string AccountNumberRequiredMessage = "Die Kontonummer ist erforderlich.";
    public const string TypeNotNegativeMessage = "Der Typ darf nicht negativ sein.";
    public const string DepartmentInvalidMessage = "Der Bereich ist ungültig.";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Das Buchungskonto wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError AccountNotFound(Guid id) => new("Buchungskonto", id);

    /// <summary>
    /// Verhindert zwei aktive Konten mit derselben Kontonummer im selben Bereich und Typ. Das
    /// Altsystem prüfte das nicht; es sucht die Beschreibung eines Kontos aber über Kontonummer
    /// und Typ und nimmt bei mehreren Treffern einen beliebigen
    /// (<c>usp_INVO_CRPT_GetSesamTransfer</c>). In einem anderen Bereich oder Typ darf sich die
    /// Kontonummer wiederholen.
    /// </summary>
    public static async Task<ConflictError?> FindNumberConflictAsync(
        ILedgerAccountRepository repository,
        string? accountNumber,
        int typeNumber,
        Guid? departmentId,
        LedgerAccountId? except,
        CancellationToken cancellationToken)
    {
        var number = LedgerAccount.NormalizeAccountNumber(accountNumber);
        if (number.Length == 0)
        {
            return null;
        }

        var accounts = await repository.ListAsync(cancellationToken);
        var exists = accounts.Any(account =>
            account.TypeNumber == typeNumber
            && account.DepartmentId == departmentId
            && string.Equals(account.AccountNumber, number, StringComparison.Ordinal)
            && (except is null || account.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Buchungskonto", number) : null;
    }
}
