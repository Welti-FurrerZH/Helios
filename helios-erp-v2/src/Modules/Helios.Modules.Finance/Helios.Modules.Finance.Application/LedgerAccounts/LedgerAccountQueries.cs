using FluentResults;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.LedgerAccounts;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Buchungskonto» (brauchen das Leserecht der Maske)
// ---------------------------------------------------------------------------

/// <summary>
/// Alle Buchungskonten des Mandanten, sortiert nach Kontonummer
/// (Altsystem: <c>usp_COMM_GetLedgerAccount</c>).
/// </summary>
public sealed record ListLedgerAccounts : IQuery<IReadOnlyList<LedgerAccountDto>>;

public sealed class ListLedgerAccountsHandler(
    ILedgerAccountRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListLedgerAccounts, IReadOnlyList<LedgerAccountDto>>
{
    public async Task<Result<IReadOnlyList<LedgerAccountDto>>> Handle(ListLedgerAccounts query, CancellationToken cancellationToken)
    {
        var permission = LedgerAccountSupport.EnsurePermission(currentUser, LedgerAccountPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var accounts = await repository.ListAsync(cancellationToken);

        IReadOnlyList<LedgerAccountDto> result = accounts.InListOrder().Select(account => account.ToDto()).ToList();
        return Result.Ok(result);
    }
}

/// <summary>Ein Buchungskonto.</summary>
public sealed record GetLedgerAccount(Guid Id) : IQuery<LedgerAccountDto>;

public sealed class GetLedgerAccountHandler(
    ILedgerAccountRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetLedgerAccount, LedgerAccountDto>
{
    public async Task<Result<LedgerAccountDto>> Handle(GetLedgerAccount query, CancellationToken cancellationToken)
    {
        var permission = LedgerAccountSupport.EnsurePermission(currentUser, LedgerAccountPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var account = await repository.GetByIdAsync(LedgerAccountId.From(query.Id), cancellationToken);
        return account is null
            ? Result.Fail<LedgerAccountDto>(LedgerAccountSupport.AccountNotFound(query.Id))
            : Result.Ok(account.ToDto());
    }
}

// ---------------------------------------------------------------------------
// Buchungskonten für andere Masken (Auswahllisten)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Buchungskonten für die Auswahllisten anderer Masken (Altsystem:
/// <c>usp_COMM_GetLedgerAccount</c> in den Contexts «Invoice», «InvoiceSeries», «Item» und
/// «PostOrder»), sortiert nach Kontonummer.
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Buchungskonto»:
/// wer Artikel oder Rechnungen bearbeitet, muss die Konten sehen, ohne sie verwalten zu dürfen.
/// </remarks>
/// <param name="DepartmentId">
/// Nur Konten dieses Bereichs; Konten ohne Bereich gehören dann nicht dazu (wie im Altsystem).
/// Ohne Angabe die Konten aller Bereiche.
/// </param>
/// <param name="TypeNumber">
/// Nur Konten dieses Typs (Nummer im Typ «Kontoart», Gruppenschlüssel 1152); ohne Angabe alle.
/// </param>
public sealed record ListLedgerAccountOptions(Guid? DepartmentId = null, int? TypeNumber = null)
    : IQuery<IReadOnlyList<LedgerAccountOptionDto>>;

public sealed class ListLedgerAccountOptionsHandler(
    ILedgerAccountRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListLedgerAccountOptions, IReadOnlyList<LedgerAccountOptionDto>>
{
    public async Task<Result<IReadOnlyList<LedgerAccountOptionDto>>> Handle(ListLedgerAccountOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<LedgerAccountOptionDto>>(new UnauthorizedError());
        }

        var accounts = await repository.ListAsync(cancellationToken);

        IReadOnlyList<LedgerAccountOptionDto> result = accounts
            .Where(account => query.DepartmentId is null || account.DepartmentId == query.DepartmentId)
            .Where(account => query.TypeNumber is null || account.TypeNumber == query.TypeNumber)
            .InListOrder()
            .Select(account => account.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}
