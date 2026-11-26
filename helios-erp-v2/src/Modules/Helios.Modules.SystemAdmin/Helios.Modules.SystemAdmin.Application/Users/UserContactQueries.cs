using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Users;

// ---------------------------------------------------------------------------
// Kontaktangaben der Benutzer für Dokumente (Druck, Mail)
// ---------------------------------------------------------------------------
//
//   var contacts = await sender.Send(new ListUserContactsByIds(userIds), cancellationToken);   // höchstens 200 Ids
//
// Druck und Mail von Offerte, Auftrag und Rechnung setzen Name, Funktion, Telefon und E-Mail der
// zuständigen Personen ein. Diese Angaben sind laut Auftraggeber für jeden angemeldeten Benutzer
// lesbar (Reg. C-051, entschieden 25.11.2026). Das Kürzel (Feld «Initiale») gehört dazu: Es steht
// auf jedem Papier, z. B. in den Verträgen als [[SachbearbeiterInitialen]] (Original FW:710).
// Die übrigen Angaben (Adresse, Sprachen, Kennzeichen, Mitarbeiter-Nummer) bleiben der Maske
// «Benutzer» vorbehalten.

/// <summary>Kontaktangaben eines Benutzers, wie Dokumente sie schreiben.</summary>
/// <param name="Id">Id des Benutzers.</param>
/// <param name="DisplayName">Vor- und Nachname, ersatzweise der Anmeldename.</param>
/// <param name="FirstName">Vorname.</param>
/// <param name="LastName">Nachname.</param>
/// <param name="JobFunction">Funktion, z. B. «Umzugsberater».</param>
/// <param name="Phone">Telefon direkt.</param>
/// <param name="Fax">Telefax.</param>
/// <param name="Email">E-Mail.</param>
/// <param name="IsDeleted">Der Benutzer ist gelöscht; seine Angaben gelten für alte Belege weiter.</param>
public sealed record UserContactDto(
    Guid Id,
    string DisplayName,
    string FirstName,
    string LastName,
    string JobFunction,
    string Phone,
    string Fax,
    string Email,
    bool IsDeleted)
{
    /// <summary>
    /// Kürzel (Feld «Initiale»); darf leer sein. Gehört wie Name, Funktion, Telefon und E-Mail zu
    /// den Angaben, die auf jedem Papier stehen (Reg. C-051).
    /// </summary>
    public string Initials { get; init; } = string.Empty;
}

/// <summary>
/// Kontaktangaben der genannten Benutzer, auch gesperrter und gelöschter, in der Reihenfolge des
/// ersten Vorkommens. Unbekannte Ids fehlen ohne Fehler. Verlangt nur eine Anmeldung.
/// </summary>
/// <param name="Ids">Höchstens <see cref="MaxIds"/> Ids, doppelte mitgezählt; grössere Mengen teilt der Aufrufer auf.</param>
public sealed record ListUserContactsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<UserContactDto>>
{
    /// <summary>Obergrenze der Ids je Aufruf (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = ListUserOptionsByIds.MaxIds;
}

public sealed class ListUserContactsByIdsHandler(
    IUserAdminRepository users,
    ICurrentUser currentUser)
    : IQueryHandler<ListUserContactsByIds, IReadOnlyList<UserContactDto>>
{
    public async Task<Result<IReadOnlyList<UserContactDto>>> Handle(ListUserContactsByIds query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<UserContactDto>>(new UnauthorizedError());
        }

        var ids = query.Ids ?? [];
        if (ids.Count > ListUserContactsByIds.MaxIds)
        {
            return Result.Fail<IReadOnlyList<UserContactDto>>(new ValidationError(
                nameof(ListUserContactsByIds.Ids),
                $"Es sind höchstens {ListUserContactsByIds.MaxIds} Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.",
                ids.Count));
        }

        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<UserContactDto>>([]);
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

        IReadOnlyList<UserContactDto> result = wanted
            .Where(byId.ContainsKey)
            .Select(id => ToContact(byId[id]))
            .ToList();

        return Result.Ok(result);
    }

    private static UserContactDto ToContact(UserOptionRow row)
    {
        var user = row.User;
        return new UserContactDto(
            user.Id.Value,
            user.DisplayName,
            user.FirstName,
            user.LastName,
            user.JobFunction,
            user.Phone,
            user.Fax,
            user.Email,
            user.IsDeleted)
        {
            Initials = user.Initials,
        };
    }
}
