using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Access;

// ---------------------------------------------------------------------------
// Interne Verwaltung des Portals (Entwurf «WMS-Portal» 5.1, 5.6, 5.7, 5.12; Routen 6.5)
// ---------------------------------------------------------------------------
//
// Maske «Zugriffsberechtigung Web» (Original WCTX/ContextAccessWeb, Menü WCTX/Dispo:185-186) und Bereich «Portal» der
// Maske «Lagerkunde» (Portalfelder des Originals WCTX/CompanyDepartment:258-262; «Erstellen» WCTX/CompanyDepartment:237-239).
// Geprüft wird auf dem Server mit den Rechten warehouse.wms.portalaccess.* (WR-P22).

/// <summary>Rechte der internen Verwaltung des Portals (WR-P22); Maske <c>ContextAccessWeb</c> im Menü-Katalog.</summary>
public static class PortalAdminPermissions
{
    public const string Prefix = "warehouse.wms.portalaccess";
    public const string View = WmsPermissions.PortalAccessView;
    public const string Edit = WmsPermissions.PortalAccessEdit;
    public const string Delete = WmsPermissions.PortalAccessDelete;
}

/// <summary>Eine Zelle der Rechte: Rolle, Funktion, «berechtigt» (WR-P15).</summary>
public sealed record PortalAccessCell(Guid RoleId, string Function, bool IsEnabled);

/// <summary>Die Rechte eines Lagerkunden für die Maske (WR-P16: Lesen schreibt nie).</summary>
/// <param name="ClientId">Der Lagerkunde.</param>
/// <param name="Version">Versionsmarke des Rechte-Kopfs; 0, solange keiner besteht.</param>
/// <param name="Roles">Die aktiven Portalrollen.</param>
/// <param name="Functions">Der Funktionskatalog (3.5).</param>
/// <param name="Cells">Die gespeicherten Zeilen aktiver Rollen; eine fehlende Zelle heisst «nicht berechtigt».</param>
public sealed record PortalAccessMatrixDto(
    Guid ClientId,
    uint Version,
    IReadOnlyList<PortalRoleDto> Roles,
    IReadOnlyList<PortalFunctionInfo> Functions,
    IReadOnlyList<PortalAccessCell> Cells);

public sealed record GetPortalAccessMatrix(Guid ClientId) : IQuery<PortalAccessMatrixDto>;

/// <summary>Speichert nur die geänderten Zellen, mit Versionsprüfung (WR-P16); liefert die neue Versionsmarke.</summary>
/// <param name="ClientId">Der Lagerkunde.</param>
/// <param name="Version">Versionsmarke des gelesenen Stands; <c>null</c> oder 0, solange kein Rechte-Kopf besteht.</param>
/// <param name="Changes">Die geänderten Zellen.</param>
public sealed record SavePortalAccessMatrix(Guid ClientId, uint? Version, IReadOnlyList<PortalAccessCell> Changes) : ICommand<uint>;

/// <summary>Portalrollen für die Maske, auf Wunsch mit deaktivierten.</summary>
public sealed record ListPortalRolesAdmin(bool IncludeInactive = true) : IQuery<IReadOnlyList<PortalRoleDto>>;

/// <summary>Legt eine Portalrolle an oder ändert sie (WR-P20); liefert die Id.</summary>
public sealed record SavePortalRole(Guid? Id, uint? Version, int Number, string Name, string Description, bool IsActive) : ICommand<Guid>;

/// <summary>Portal-Einstellungen eines Lagerkunden (3.2 <c>wms_portal_client_settings</c>).</summary>
/// <param name="ClientId">Der Lagerkunde.</param>
/// <param name="Version">Versionsmarke; 0, solange keine Einstellungen bestehen.</param>
/// <param name="IsEnabled">«Portal freigegeben» (WR-P06).</param>
/// <param name="ConfirmationRecipients">«E-Mail für Bestätigung», höchstens fünf Adressen.</param>
/// <param name="ConfirmationText">«Text für E-Mail Bestätigung» als formatierter Text (HTML der Helios-Textfelder).</param>
/// <param name="ShowItemPrices">«Preise anzeigen» (WR-P34).</param>
public sealed record PortalClientSettingsDto(
    Guid ClientId,
    uint Version,
    bool IsEnabled,
    IReadOnlyList<string> ConfirmationRecipients,
    string? ConfirmationText,
    bool ShowItemPrices);

public sealed record GetPortalClientSettings(Guid ClientId) : IQuery<PortalClientSettingsDto>;

/// <summary>Speichert die Portal-Einstellungen; das Sperren des Portals beendet alle Sitzungen (WR-P07).</summary>
public sealed record SavePortalClientSettings(
    Guid ClientId,
    uint? Version,
    bool IsEnabled,
    IReadOnlyList<string> ConfirmationRecipients,
    string? ConfirmationText,
    bool ShowItemPrices) : ICommand<uint>;

/// <summary>Ein Portalkonto in der internen Liste (5.6).</summary>
public sealed record PortalAccountAdminDto(
    Guid Id,
    uint Version,
    string Email,
    PortalContactData Contact,
    Guid RoleId,
    string RoleName,
    PortalAccountStatus Status,
    DateTimeOffset? LastSignInAt,
    DateTimeOffset? InvitedAt,
    bool HasOpenInvitation,
    bool IsMainAccount);

public sealed record ListPortalAccountsAdmin(Guid ClientId, bool IncludeDeactivated = false) : IQuery<IReadOnlyList<PortalAccountAdminDto>>;

/// <summary>Lädt ein Konto ein, auch das Hauptkonto (5.1; ersetzt «Erstellen» des Originals).</summary>
public sealed record InvitePortalAccountAdmin(Guid ClientId, PortalUserInput Input, bool IsMainAccount) : ICommand<Guid>;

public sealed record UpdatePortalAccountAdmin(Guid Id, uint Version, PortalUserInput Input) : ICommand;

public sealed record LockPortalAccountAdmin(Guid Id, uint Version) : ICommand;

public sealed record UnlockPortalAccountAdmin(Guid Id, uint Version) : ICommand;

/// <summary>Aktiviert ein deaktiviertes Konto wieder (nur intern, 3.6).</summary>
public sealed record ReactivatePortalAccount(Guid Id, uint Version) : ICommand;

/// <summary>Deaktiviert ein Konto endgültig (E-P8, WR-P13); Recht <c>.delete</c>.</summary>
public sealed record DeactivatePortalAccount(Guid Id, uint Version) : ICommand;

public sealed record ResendPortalInvitationAdmin(Guid Id) : ICommand;

/// <summary>Ein Ereignis des Protokolls eines Kontos.</summary>
public sealed record PortalEventDto(DateTimeOffset At, string Kind, string Actor, string? Detail);

public sealed record ListPortalAccountEvents(Guid Id, int Take = PortalAccountLimits.DefaultEventsTake) : IQuery<IReadOnlyList<PortalEventDto>>;

/// <summary>
/// Stichtag (5.12): je Konto «eingeladen» ohne offene Einladung eine Einladung, für einen oder alle Lagerkunden mit
/// freigegebenem Portal; liefert die Anzahl.
/// </summary>
public sealed record SendPendingPortalInvitations(Guid? ClientId) : ICommand<int>;

public sealed class GetPortalAccessMatrixValidator : AbstractValidator<GetPortalAccessMatrix>
{
    public GetPortalAccessMatrixValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist erforderlich.");
    }
}

public sealed class SavePortalAccessMatrixValidator : AbstractValidator<SavePortalAccessMatrix>
{
    /// <summary>Höchstens alle Zellen von 200 Rollen.</summary>
    public const int MaxChanges = 200 * 21;

    public SavePortalAccessMatrixValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist erforderlich.");
        RuleFor(command => command.Changes).NotNull().WithMessage("Die Änderungen fehlen.");
        RuleFor(command => command.Changes.Count).LessThanOrEqualTo(MaxChanges)
            .When(command => command.Changes is not null)
            .WithMessage($"Höchstens {MaxChanges} Änderungen je Speicherung.");
        RuleForEach(command => command.Changes).ChildRules(cell =>
        {
            cell.RuleFor(change => change.RoleId).NotEmpty().WithMessage("Die Rolle ist erforderlich.");
            cell.RuleFor(change => change.Function)
                .Must(PortalFunctions.IsKnown)
                .WithMessage(change => $"Die Funktion «{change.Function}» ist nicht bekannt.");
        });
    }
}

public sealed class SavePortalRoleValidator : AbstractValidator<SavePortalRole>
{
    public SavePortalRoleValidator()
    {
        RuleFor(command => command.Id).NotEqual(Guid.Empty).WithMessage("Die Rolle ist ungültig.");
        RuleFor(command => command.Version).NotNull().When(command => command.Id is not null)
            .WithMessage("Beim Ändern ist die Versionsmarke Pflicht.");
        RuleFor(command => command.Number).GreaterThan(0).WithMessage("Die Nummer muss grösser als 0 sein.");
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage("Der Name ist erforderlich.")
            .MaximumLength(PortalLimits.RoleNameMaxLength).WithMessage($"Der Name darf höchstens {PortalLimits.RoleNameMaxLength} Zeichen lang sein.");
        RuleFor(command => command.Description).MaximumLength(1_000).WithMessage("Die Beschreibung darf höchstens 1000 Zeichen lang sein.");
    }
}

public sealed class GetPortalClientSettingsValidator : AbstractValidator<GetPortalClientSettings>
{
    public GetPortalClientSettingsValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist erforderlich.");
    }
}

public sealed class SavePortalClientSettingsValidator : AbstractValidator<SavePortalClientSettings>
{
    /// <summary>Höchste Länge des formatierten Texts.</summary>
    public const int ConfirmationTextMaxLength = 20_000;

    public SavePortalClientSettingsValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist erforderlich.");
        RuleFor(command => command.ConfirmationRecipients).NotNull().WithMessage("Die Empfänger fehlen.");
        RuleFor(command => command.ConfirmationRecipients.Count).LessThanOrEqualTo(PortalLimits.MaxRecipients)
            .When(command => command.ConfirmationRecipients is not null)
            .WithMessage($"Höchstens {PortalLimits.MaxRecipients} Adressen für die Bestätigung.");
        RuleForEach(command => command.ConfirmationRecipients)
            .Must(address => PortalText.IsEmail(PortalText.Clean(address)))
            .WithMessage(address => $"«{address}» ist keine gültige E-Mail-Adresse.");
        RuleFor(command => command.ConfirmationText).MaximumLength(ConfirmationTextMaxLength)
            .WithMessage($"Der Text darf höchstens {ConfirmationTextMaxLength} Zeichen lang sein.");
    }
}

public sealed class ListPortalAccountsAdminValidator : AbstractValidator<ListPortalAccountsAdmin>
{
    public ListPortalAccountsAdminValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist erforderlich.");
    }
}

public sealed class InvitePortalAccountAdminValidator : AbstractValidator<InvitePortalAccountAdmin>
{
    public InvitePortalAccountAdminValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist erforderlich.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder fehlen.").SetValidator(new PortalUserInputValidator());
    }
}

public sealed class UpdatePortalAccountAdminValidator : AbstractValidator<UpdatePortalAccountAdmin>
{
    public UpdatePortalAccountAdminValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Das Konto ist erforderlich.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder fehlen.").SetValidator(new PortalUserInputValidator());
    }
}

public sealed class ListPortalAccountEventsValidator : AbstractValidator<ListPortalAccountEvents>
{
    public ListPortalAccountEventsValidator()
    {
        RuleFor(query => query.Id).NotEmpty().WithMessage("Das Konto ist erforderlich.");
        RuleFor(query => query.Take).InclusiveBetween(1, PortalAccountLimits.MaxEventsTake)
            .WithMessage($"Es sind 1 bis {PortalAccountLimits.MaxEventsTake} Ereignisse möglich.");
    }
}

public sealed class SendPendingPortalInvitationsValidator : AbstractValidator<SendPendingPortalInvitations>
{
    public SendPendingPortalInvitationsValidator()
    {
        RuleFor(command => command.ClientId).NotEqual(Guid.Empty).WithMessage("Der Lagerkunde ist ungültig.");
    }
}
