using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Types;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Typen»
// ---------------------------------------------------------------------------

/// <summary>
/// Alle Typen der Firma mit ihren Werten, sortiert nach Beschreibung
/// (Altsystem: <c>usp_COMM_GetTypeMaster</c> ohne Einschränkung).
/// </summary>
public sealed record ListTypeGroups : IQuery<IReadOnlyList<TypeGroupDto>>;

public sealed class ListTypeGroupsHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListTypeGroups, IReadOnlyList<TypeGroupDto>>
{
    public async Task<Result<IReadOnlyList<TypeGroupDto>>> Handle(ListTypeGroups query, CancellationToken cancellationToken)
    {
        var permission = TypeSupport.EnsurePermission(currentUser, TypePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var groups = await repository.ListAsync(cancellationToken);

        IReadOnlyList<TypeGroupDto> result = groups
            .OrderBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => group.Key)
            .Select(group => group.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Typ mit seinen Werten.</summary>
public sealed record GetTypeGroup(Guid Id) : IQuery<TypeGroupDto>;

public sealed class GetTypeGroupHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetTypeGroup, TypeGroupDto>
{
    public async Task<Result<TypeGroupDto>> Handle(GetTypeGroup query, CancellationToken cancellationToken)
    {
        var permission = TypeSupport.EnsurePermission(currentUser, TypePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TypeGroupId.From(query.Id), cancellationToken);
        return group is null
            ? Result.Fail<TypeGroupDto>(TypeSupport.GroupNotFound(query.Id))
            : Result.Ok(group.ToDto());
    }
}

// ---------------------------------------------------------------------------
// Werte eines Typs für andere Masken (Auswahllisten)
// ---------------------------------------------------------------------------

/// <summary>Reihenfolge der Werte einer Auswahlliste.</summary>
public enum TypeValueOrder
{
    /// <summary>Nach Beschreibung (Altsystem seit 2016).</summary>
    Name = 0,

    /// <summary>Nach Nummer (Altsystem bis 2016); sinnvoll für Abläufe wie einen Status.</summary>
    Number = 1,
}

/// <summary>
/// Die Werte eines Typs für die Auswahllisten anderer Masken, z. B.
/// <c>new ListTypeValues(TypeGroupKeys.ItemGroupType)</c>
/// (Altsystem: <c>usp_COMM_GetTypeMaster</c> mit <c>@intParentID</c>).
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Typen»: wer
/// Kunden bearbeitet, muss die Kundentypen sehen, ohne die Typen verwalten zu dürfen.
/// Gelesen werden die Typen der Firma der laufenden Anfrage.
/// </remarks>
/// <param name="GroupKey">Fester Schlüssel des Typs (<see cref="TypeGroupDto.Key"/>).</param>
/// <param name="Language">
/// Sprachcode für die Beschreibung, z. B. «en» für ein Dokument in Englisch. Ohne Angabe oder
/// ohne Text in dieser Sprache gilt Deutsch.
/// </param>
/// <param name="IncludeDeleted">
/// Liefert auch gelöschte Werte, um die Nummer in einem alten Datensatz zu beschriften. Für
/// die Auswahl in einem Formular bleibt es bei <c>false</c>.
/// </param>
public sealed record ListTypeValues(
    int GroupKey,
    string? Language = null,
    TypeValueOrder Order = TypeValueOrder.Name,
    bool IncludeDeleted = false) : IQuery<IReadOnlyList<TypeValueItem>>;

public sealed class ListTypeValuesValidator : AbstractValidator<ListTypeValues>
{
    public ListTypeValuesValidator()
    {
        RuleFor(query => query.GroupKey).GreaterThan(0);
        RuleFor(query => query.Language).MaximumLength(TypeValue.LanguageMaxLength);
        RuleFor(query => query.Order).IsInEnum();
    }
}

public sealed class ListTypeValuesHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListTypeValues, IReadOnlyList<TypeValueItem>>
{
    public async Task<Result<IReadOnlyList<TypeValueItem>>> Handle(ListTypeValues query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<TypeValueItem>>(new UnauthorizedError());
        }

        var group = await repository.FindByKeyAsync(query.GroupKey, cancellationToken);
        if (group is null)
        {
            // Ein unbekannter Schlüssel ist ein Fehler der aufrufenden Maske oder der Daten und
            // soll auffallen; eine leere Liste sähe aus wie ein Typ ohne Werte.
            return Result.Fail<IReadOnlyList<TypeValueItem>>(new NotFoundError("Typ", query.GroupKey));
        }

        var values = (query.IncludeDeleted ? group.Values : group.ActiveValues)
            .Select(value => new TypeValueItem(
                value.Id.Value,
                value.Number,
                value.NameIn(query.Language),
                value.Abbreviation,
                value.IsDeleted));

        IReadOnlyList<TypeValueItem> result = query.Order == TypeValueOrder.Number
            ? values.OrderBy(value => value.Number).ToList()
            : values
                .OrderBy(value => value.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(value => value.Number)
                .ToList();

        return Result.Ok(result);
    }
}
