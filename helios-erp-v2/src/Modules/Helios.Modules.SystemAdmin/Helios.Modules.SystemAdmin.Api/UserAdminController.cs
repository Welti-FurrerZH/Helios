using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben eines Benutzers beim Anlegen. Ein Passwort gehört nicht dazu.</summary>
public sealed record UserRequest(
    string? UserName,
    string? FirstName,
    string? LastName,
    string? Initials,
    int? AbacusNumber,
    string? Email,
    string? Phone,
    string? Fax,
    string? Website,
    string? Street,
    string? PostalCode,
    string? City,
    string? JobFunction,
    string? ManagementLevel,
    string? LanguageCode,
    string? WorkLanguageCode,
    bool IsLocked,
    bool IsFieldStaff,
    bool CanTransferOrders,
    bool IsMiddleman,
    bool CanLockCustomers,
    bool CanEditInvoiceValueDate);

/// <summary>Angaben eines Benutzers beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateUserRequest(
    uint Version,
    string? UserName,
    string? FirstName,
    string? LastName,
    string? Initials,
    int? AbacusNumber,
    string? Email,
    string? Phone,
    string? Fax,
    string? Website,
    string? Street,
    string? PostalCode,
    string? City,
    string? JobFunction,
    string? ManagementLevel,
    string? LanguageCode,
    string? WorkLanguageCode,
    bool IsLocked,
    bool IsFieldStaff,
    bool CanTransferOrders,
    bool IsMiddleman,
    bool CanLockCustomers,
    bool CanEditInvoiceValueDate);

/// <summary>
/// Maske «Benutzer»: Benutzer der Firma des Angemeldeten und Benutzer ohne Firmenzuordnung.
/// Schreibende Aufrufe liefern den Benutzer im Stand nach dem Speichern zurück.
/// </summary>
/// <remarks>
/// Teilt sich den Pfad mit <see cref="UsersController"/>, der das Passwort setzt
/// (<c>PUT {id}/password</c>).
/// </remarks>
[Route("api/v1/system/users")]
public sealed class UserAdminController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Name der Route des Einzelabrufs. Routennamen gelten für die ganze Anwendung und
    /// müssen eindeutig sein; deshalb trägt er den Namen der Maske.
    /// </summary>
    private const string GetByIdRoute = "Users.GetById";

    /// <summary>Alle Benutzer der Maske, sortiert nach Nachname, Vorname und Benutzername.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListUsers(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Benutzer der eigenen Firma für die Auswahllisten anderer Masken (Offerte, Auftrag, Adresse),
    /// sortiert nach dem angezeigten Namen. Verlangt nur eine Anmeldung, nicht das Leserecht der
    /// Maske «Benutzer».
    /// </summary>
    /// <param name="includeInactive">Auch gesperrte Benutzer liefern (zum Beschriften bestehender Datensätze).</param>
    /// <param name="includeDeleted">Auch gelöschte Benutzer liefern, die der Firma noch zugeordnet sind (zum Beschriften bestehender Datensätze).</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<UserOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] bool includeInactive = false,
        [FromQuery] bool includeDeleted = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListUserOptions(includeInactive, includeDeleted), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Ein Benutzer für die Anzeige in anderen Masken, auch ein gesperrter, gelöschter oder der
    /// Firma nicht mehr zugeordneter (gekennzeichnet). Verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("options/{id:guid}")]
    [ProducesResponseType<UserOptionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Option(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetUserOption(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Mehrere Benutzer für die Listen anderer Masken in einem Aufruf, auch gesperrte, gelöschte
    /// und der Firma nicht mehr zugeordnete; unbekannte Ids fehlen in der Antwort. Verlangt nur
    /// eine Anmeldung.
    /// </summary>
    /// <param name="ids">Die Ids als JSON-Liste, höchstens 200.</param>
    [HttpPost("options/by-ids")]
    [ProducesResponseType<IReadOnlyList<UserOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OptionsByIds([FromBody] IReadOnlyList<Guid>? ids, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListUserOptionsByIds(ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetUser(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Benutzer an. Er hat noch kein Passwort und keine Firmenzuordnung.</summary>
    [HttpPost]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] UserRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateUser(
                body.UserName ?? string.Empty,
                body.FirstName,
                body.LastName,
                body.Initials,
                body.AbacusNumber,
                body.Email,
                body.Phone,
                body.Fax,
                body.Website,
                body.Street,
                body.PostalCode,
                body.City,
                body.JobFunction,
                body.ManagementLevel,
                body.LanguageCode,
                body.WorkLanguageCode,
                body.IsLocked,
                body.IsFieldStaff,
                body.CanTransferOrders,
                body.IsMiddleman,
                body.CanLockCustomers,
                body.CanEditInvoiceValueDate),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetUser(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert einen Benutzer; das Feld «Gesperrt» sperrt und entsperrt ihn.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateUserRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateUser(
                id,
                body.Version,
                body.UserName ?? string.Empty,
                body.FirstName,
                body.LastName,
                body.Initials,
                body.AbacusNumber,
                body.Email,
                body.Phone,
                body.Fax,
                body.Website,
                body.Street,
                body.PostalCode,
                body.City,
                body.JobFunction,
                body.ManagementLevel,
                body.LanguageCode,
                body.WorkLanguageCode,
                body.IsLocked,
                body.IsFieldStaff,
                body.CanTransferOrders,
                body.IsMiddleman,
                body.CanLockCustomers,
                body.CanEditInvoiceValueDate),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetUser(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht den Benutzer und beendet seine Sitzungen. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteUser(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
