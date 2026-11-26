using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Users;

// ---------------------------------------------------------------------------
// Benutzer für andere Masken (Auswahllisten und Namen)
// ---------------------------------------------------------------------------
//
//   var users = await sender.Send(new ListUserOptions(), cancellationToken);
//   var all   = await sender.Send(new ListUserOptions(IncludeInactive: true, IncludeDeleted: true), cancellationToken);
//   var user  = await sender.Send(new GetUserOption(userId), cancellationToken);           // auch gelöscht oder nicht mehr in der Firma
//   var names = await sender.Send(new ListUserOptionsByIds(userIds), cancellationToken);   // höchstens 200 Ids
//
// Offerte, Dossier und Auftrag wählen daraus Sachbearbeiter, Berater/Vermittler und Verkäufer
// und prüfen deren Kennzeichen auf dem Server, die Adresse wählt den Verantwortlichen. Die Liste
// der Maske «Benutzer» (ListUsers) verlangt deren Leserecht und trägt Angaben, die nur die
// Verwaltung braucht; deshalb gibt es diese eigenen Abfragen. Alle verlangen nur eine Anmeldung
// und lesen die Datenbank je Aufruf einmal.

/// <summary>
/// Eintrag der Auswahlliste «Benutzer», wie andere Masken (Offerte, Dossier, Auftrag, Adresse)
/// ihn lesen.
/// </summary>
/// <remarks>
/// <para>
/// Bewusst ohne E-Mail, Telefon, Anschrift, Rolle und Rechte: Wer einen Benutzer nur auswählt,
/// erfährt nicht mehr, als die Auswahl braucht.
/// </para>
/// <para>
/// Die Kennzeichen bestimmen, in welcher Auswahl ein Benutzer steht (Original, Maske «Auftrag»:
/// Sachbearbeiter = nicht «Vermittler»; Berater/Vermittler = «Aussendienst» oder «Vermittler»;
/// Verkäufer = «Aussendienst» und nicht «Vermittler») und was er in anderen Masken darf.
/// </para>
/// </remarks>
/// <param name="DisplayName">Vor- und Nachname, ersatzweise der Anmeldename.</param>
/// <param name="UserName">Anmeldename.</param>
/// <param name="Initials">Kürzel (Feld «Initiale»); darf leer sein.</param>
/// <param name="IsLocked">
/// Feld «Gesperrt». Gesperrte Benutzer erscheinen in der Liste nur, wenn sie ausdrücklich
/// verlangt sind, und dienen dann dazu, einen bestehenden Datensatz zu beschriften.
/// </param>
/// <param name="DepartmentId">
/// Bereich, in dem der Benutzer in dieser Firma arbeitet; <c>null</c> ohne Bereich oder ohne
/// Zuordnung zur Firma.
/// </param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intUserID</c>); damit ordnen Übernahmen anderer Masken ihre Verweise zu.</param>
public sealed record UserOptionDto(
    Guid Id,
    string DisplayName,
    string UserName,
    string Initials,
    bool IsLocked,
    Guid? DepartmentId,
    int? LegacyId)
{
    /// <summary>«Aussendienst» (Altsystem: <c>IsUserAway</c>, irreführend benannt).</summary>
    public bool IsFieldStaff { get; init; }

    /// <summary>«Vermittler» (Altsystem: <c>IsMiddleman</c>).</summary>
    public bool IsMiddleman { get; init; }

    /// <summary>«Kann Kunde sperren» (Altsystem: <c>IsCanLockCustomer</c>).</summary>
    public bool CanLockCustomers { get; init; }

    /// <summary>
    /// «Auftragstransfer» (Altsystem: <c>IsUserOnline</c>, irreführend benannt): der Benutzer darf
    /// im Dossier Aufträge übertragen.
    /// </summary>
    public bool CanTransferOrders { get; init; }

    /// <summary>Logisch gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar.</summary>
    public bool IsDeleted { get; init; }

    /// <summary>
    /// Der Benutzer hat eine nicht gelöschte Zuordnung zur Firma der Sitzung (Maske
    /// «Firmenbenutzer»). In <see cref="ListUserOptions"/> immer <c>true</c>; nach Id auch
    /// <c>false</c> («nicht mehr in der Firma»), dann ohne Bereich.
    /// </summary>
    public bool IsCompanyMember { get; init; } = true;
}

/// <summary>
/// Die Benutzer der Firma der Sitzung für die Auswahllisten anderer Masken, sortiert nach dem
/// Benutzernamen, den die Auswahllisten wie das Original zeigen (Altsystem: <c>usp_COMM_GetUser</c>
/// in den Masken «Offerte», «Auftrag» und «Adresse», sortiert nach Nachname und Vorname, ohne
/// Trennung nach Firma; der Benutzername beginnt dort mit dem Nachnamen).
/// </summary>
/// <remarks>
/// <para>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Benutzer»: Wer
/// eine Offerte erfasst, muss den Sachbearbeiter wählen können, ohne Benutzer verwalten zu dürfen.
/// </para>
/// <para>
/// Geliefert werden nur Benutzer, die dieser Firma zugeordnet sind (Maske «Firmenbenutzer»).
/// Gelöschte Benutzer erscheinen nur auf Verlangen; Benutzer ohne Zuordnung, mit gelöschter
/// Zuordnung und Benutzer anderer Firmen erscheinen nie (dafür <see cref="GetUserOption"/> und
/// <see cref="ListUserOptionsByIds"/>). Ohne Firma der Sitzung ist die Liste leer.
/// </para>
/// </remarks>
/// <param name="IncludeInactive">
/// Auch gesperrte Benutzer liefern, um eine bestehende Zuordnung zu beschriften. Für eine neue
/// Auswahl bleibt es bei <c>false</c>.
/// </param>
/// <param name="IncludeDeleted">
/// Auch logisch gelöschte Benutzer liefern, die der Firma noch zugeordnet sind
/// (<see cref="UserOptionDto.IsDeleted"/>), um bestehende Datensätze zu beschriften. Für eine
/// neue Auswahl bleibt es bei <c>false</c>.
/// </param>
public sealed record ListUserOptions(bool IncludeInactive = false, bool IncludeDeleted = false) : IQuery<IReadOnlyList<UserOptionDto>>;

public sealed class ListUserOptionsHandler(
    IUserAdminRepository users,
    ICurrentUser currentUser)
    : IQueryHandler<ListUserOptions, IReadOnlyList<UserOptionDto>>
{
    public async Task<Result<IReadOnlyList<UserOptionDto>>> Handle(ListUserOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<UserOptionDto>>(new UnauthorizedError());
        }

        // Ohne Firma der Sitzung gibt es keine Firmenbenutzer.
        if (currentUser.TenantId is not { IsEmpty: false } companyId)
        {
            return Result.Ok<IReadOnlyList<UserOptionDto>>([]);
        }

        // Der Bereich steht an der Zuordnung zur Firma, nicht am Benutzer; beides kommt aus
        // einer Abfrage.
        var rows = await users.ListOptionRowsAsync(companyId, query.IncludeDeleted, cancellationToken);

        IReadOnlyList<UserOptionDto> result = rows
            .Where(row => row.IsCompanyMember)
            .Where(row => query.IncludeInactive || !row.User.IsLocked)
            .Where(row => query.IncludeDeleted || !row.User.IsDeleted)
            .OrderBy(row => row.User.UserName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.User.NormalizedUserName, StringComparer.Ordinal)
            .Select(row => row.ToOptionDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Ein Benutzer anhand seiner Id für die Anzeige in anderen Masken, auch wenn er gesperrt,
/// gelöscht (<see cref="UserOptionDto.IsDeleted"/>) oder der Firma nicht mehr zugeordnet ist
/// (<see cref="UserOptionDto.IsCompanyMember"/>): Bestehende Datensätze zeigen ihn weiterhin.
/// </summary>
/// <remarks>
/// Verlangt nur eine Anmeldung. Der Bereich stammt aus der Zuordnung zur Firma der Sitzung und
/// fehlt ohne sie. Eine unbekannte Id meldet «nicht gefunden».
/// </remarks>
public sealed record GetUserOption(Guid Id) : IQuery<UserOptionDto>;

public sealed class GetUserOptionHandler(
    IUserAdminRepository users,
    ICurrentUser currentUser)
    : IQueryHandler<GetUserOption, UserOptionDto>
{
    public async Task<Result<UserOptionDto>> Handle(GetUserOption query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<UserOptionDto>(new UnauthorizedError());
        }

        var rows = await users.ListOptionRowsByIdsAsync(
            [UserId.From(query.Id)],
            UserOptionSupport.CompanyOf(currentUser),
            cancellationToken);

        var row = rows.FirstOrDefault(candidate => candidate.User.Id.Value == query.Id);
        return row is null
            ? Result.Fail<UserOptionDto>(UserAdminSupport.UserNotFound(query.Id))
            : Result.Ok(row.ToOptionDto());
    }
}

/// <summary>
/// Mehrere Benutzer anhand ihrer Ids in einem einzigen Datenbankzugriff: Andere Module holen
/// damit die Namen für ihre eigenen Listen gebündelt statt je Zeile (Vertrag 2.1, K-2). Geliefert
/// werden auch gesperrte, gelöschte und der Firma nicht mehr zugeordnete Benutzer, gekennzeichnet
/// wie bei <see cref="GetUserOption"/>.
/// </summary>
/// <remarks>
/// Jeder gefundene Benutzer erscheint genau einmal, in der Reihenfolge seines ersten Vorkommens
/// in der Anfrage. Unbekannte Ids (auch die leere Id) fehlen in der Antwort, ohne Fehler: Was der
/// Aufrufer nicht erhält, gibt es nicht (K-4). Eine leere Liste ergibt eine leere Antwort ohne
/// Datenbankzugriff. Verlangt nur eine Anmeldung.
/// </remarks>
/// <param name="Ids">
/// Höchstens <see cref="ListUserOptionsByIds.MaxIds"/> Ids, doppelte mitgezählt; grössere Mengen
/// teilt der Aufrufer auf (K-6).
/// </param>
public sealed record ListUserOptionsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<UserOptionDto>>
{
    /// <summary>Obergrenze der Ids je Aufruf (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = 200;
}

public sealed class ListUserOptionsByIdsHandler(
    IUserAdminRepository users,
    ICurrentUser currentUser)
    : IQueryHandler<ListUserOptionsByIds, IReadOnlyList<UserOptionDto>>
{
    public async Task<Result<IReadOnlyList<UserOptionDto>>> Handle(ListUserOptionsByIds query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<UserOptionDto>>(new UnauthorizedError());
        }

        var ids = query.Ids ?? [];
        if (ids.Count > ListUserOptionsByIds.MaxIds)
        {
            return Result.Fail<IReadOnlyList<UserOptionDto>>(new ValidationError(
                nameof(ListUserOptionsByIds.Ids),
                $"Es sind höchstens {ListUserOptionsByIds.MaxIds} Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.",
                ids.Count));
        }

        // Jede Id einmal, in der Reihenfolge der Anfrage; ohne Ids kein Datenbankzugriff.
        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<UserOptionDto>>([]);
        }

        var rows = await users.ListOptionRowsByIdsAsync(
            wanted.Select(UserId.From).ToList(),
            UserOptionSupport.CompanyOf(currentUser),
            cancellationToken);
        var byId = new Dictionary<Guid, UserOptionRow>(rows.Count);
        foreach (var row in rows)
        {
            byId.TryAdd(row.User.Id.Value, row);
        }

        IReadOnlyList<UserOptionDto> result = wanted
            .Where(byId.ContainsKey)
            .Select(id => byId[id].ToOptionDto())
            .ToList();

        return Result.Ok(result);
    }
}

internal static class UserOptionSupport
{
    /// <summary>Die Firma der Sitzung; ohne Firma <see cref="TenantId.Empty"/> (dann ist niemand zugeordnet).</summary>
    public static TenantId CompanyOf(ICurrentUser currentUser) =>
        currentUser.TenantId is { IsEmpty: false } companyId ? companyId : TenantId.Empty;

    public static UserOptionDto ToOptionDto(this UserOptionRow row) =>
        new(
            row.User.Id.Value,
            row.User.DisplayName,
            row.User.UserName,
            row.User.Initials,
            row.User.IsLocked,
            row.DepartmentId?.Value,
            row.User.LegacyId)
        {
            IsFieldStaff = row.User.IsFieldStaff,
            IsMiddleman = row.User.IsMiddleman,
            CanLockCustomers = row.User.CanLockCustomers,
            CanTransferOrders = row.User.CanTransferOrders,
            IsDeleted = row.User.IsDeleted,
            IsCompanyMember = row.IsCompanyMember,
        };
}
