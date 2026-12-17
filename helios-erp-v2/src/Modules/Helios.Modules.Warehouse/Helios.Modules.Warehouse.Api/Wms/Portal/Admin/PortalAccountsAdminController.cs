using Helios.Modules.Warehouse.Application.Wms.Portal.Access;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Admin;

/// <summary>Konto intern einladen, auch als Hauptkonto des Lagerkunden.</summary>
public sealed record PortalAccountInviteRequest(string? Email, PortalContactData? Contact, Guid RoleId, bool IsMainAccount)
{
    public PortalUserInput ToInput() => new(Email ?? string.Empty, Contact ?? PortalContactData.Empty, RoleId);
}

/// <summary>Konto intern ändern, mit Versionsmarke.</summary>
public sealed record PortalAccountUpdateRequest(uint Version, string? Email, PortalContactData? Contact, Guid RoleId)
{
    public PortalUserInput ToInput() => new(Email ?? string.Empty, Contact ?? PortalContactData.Empty, RoleId);
}

/// <summary>Zustand ändern mit Versionsmarke.</summary>
public sealed record PortalAccountVersionRequest(uint Version);

/// <summary>Anzahl versandter Einladungen.</summary>
public sealed record PortalInvitationsSentDto(int Count);

/// <summary>
/// Portalkonten intern (Entwurf «Kundenportal» 5.6, 5.12, 6.5): ohne Einschränkung auf das Hauptkonto; Deaktivieren mit
/// <c>warehouse.wms.portalaccess.delete</c>. Ersetzt das «Erstellen» der Maske Lagerkunde
/// (<c>WCTX/CompanyDepartment:237-239</c>) und die Benutzerverwaltung der Web-API (<c>AC:203-544</c>).
/// </summary>
[Route("api/v1/warehouse/wms/portal")]
public sealed class PortalAccountsAdminController(ISender sender) : ApiController(sender)
{
    /// <summary>Konten eines Lagerkunden, Hauptkonto zuerst.</summary>
    [HttpGet("clients/{clientId:guid}/accounts", Name = "PortalAccountsAdmin.List")]
    [ProducesResponseType<IReadOnlyList<PortalAccountAdminDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid clientId, [FromQuery] bool? includeDeactivated, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalAccountsAdmin(clientId, includeDeactivated ?? false), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Lädt ein Konto ein; die Mail mit dem Link geht über die Ausgangsliste.</summary>
    [HttpPost("clients/{clientId:guid}/accounts", Name = "PortalAccountsAdmin.Invite")]
    [ProducesResponseType<PortalAccountAdminDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Invite(Guid clientId, [FromBody] PortalAccountInviteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var created = await Sender.Send(new InvitePortalAccountAdmin(clientId, request.ToInput(), request.IsMainAccount), cancellationToken);
        return created.IsSuccess ? await Account(clientId, created.Value, StatusCodes.Status201Created, cancellationToken) : Failure(created);
    }

    [HttpPut("accounts/{id:guid}", Name = "PortalAccountsAdmin.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid id, [FromBody] PortalAccountUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new UpdatePortalAccountAdmin(id, request.Version, request.ToInput()), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    [HttpPost("accounts/{id:guid}/lock", Name = "PortalAccountsAdmin.Lock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Lock(Guid id, [FromBody] PortalAccountVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new LockPortalAccountAdmin(id, request.Version), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    [HttpPost("accounts/{id:guid}/unlock", Name = "PortalAccountsAdmin.Unlock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unlock(Guid id, [FromBody] PortalAccountVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new UnlockPortalAccountAdmin(id, request.Version), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Aktiviert ein deaktiviertes Konto wieder: «eingeladen», neue Einladung.</summary>
    [HttpPost("accounts/{id:guid}/reactivate", Name = "PortalAccountsAdmin.Reactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reactivate(Guid id, [FromBody] PortalAccountVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new ReactivatePortalAccount(id, request.Version), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Deaktiviert ein Konto endgültig (nie gelöscht, E-P8); Recht <c>.delete</c>.</summary>
    [HttpPost("accounts/{id:guid}/deactivate", Name = "PortalAccountsAdmin.Deactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Deactivate(Guid id, [FromBody] PortalAccountVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new DeactivatePortalAccount(id, request.Version), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    [HttpPost("accounts/{id:guid}/resend-invitation", Name = "PortalAccountsAdmin.ResendInvitation")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ResendInvitation(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ResendPortalInvitationAdmin(id), cancellationToken);
        return result.IsSuccess ? Accepted() : Failure(result);
    }

    /// <summary>Protokoll eines Kontos, neueste zuerst.</summary>
    [HttpGet("accounts/{id:guid}/events", Name = "PortalAccountsAdmin.Events")]
    [ProducesResponseType<IReadOnlyList<PortalEventDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Events(Guid id, [FromQuery] int? take, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalAccountEvents(id, take ?? PortalAccountLimits.DefaultEventsTake), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Stichtag (5.12): Einladungen an alle eingeladenen Konten ohne offene Einladung.</summary>
    [HttpPost("invitations/send-pending", Name = "PortalAccountsAdmin.SendPendingInvitations")]
    [ProducesResponseType<PortalInvitationsSentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendPendingInvitations([FromQuery] Guid? clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SendPendingPortalInvitations(clientId), cancellationToken);
        return result.IsSuccess ? Ok(new PortalInvitationsSentDto(result.Value)) : Failure(result);
    }

    private async Task<IActionResult> Account(Guid clientId, Guid id, int status, CancellationToken cancellationToken)
    {
        var accounts = await Sender.Send(new ListPortalAccountsAdmin(clientId, IncludeDeactivated: true), cancellationToken);
        if (accounts.IsFailed)
        {
            return Failure(accounts);
        }

        var account = accounts.Value.FirstOrDefault(entry => entry.Id == id);
        return account is null ? NotFound() : StatusCode(status, account);
    }
}
