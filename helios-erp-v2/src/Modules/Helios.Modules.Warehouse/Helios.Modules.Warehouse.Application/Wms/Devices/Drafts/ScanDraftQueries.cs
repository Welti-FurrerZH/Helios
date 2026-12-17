using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;

/// <summary>
/// Kontext der App nach der Anmeldung (Route <c>GET context</c>; Entwurf «Scanner-App» 6.6): Name und Personal-Nr.
/// (Kopfzeile wie <c>LoginViewModel.cs</c>/<c>AppShell.cs</c>), Standort, Rechte am Gerät für das Menü (WR-S06), Band
/// der Umgebung (WR-S53), offene Listen (WR-S20). Eine eigene Übersicht der Listen gibt es nicht (im Original ohne
/// Fundstelle; C-097): Die App liest die offenen Listen aus dem Kontext.
/// </summary>
public sealed record GetScannerContext : IQuery<ScannerContextDto>;

/// <summary>Eine eigene Liste (Route <c>GET drafts/{id}</c>).</summary>
public sealed record GetScanDraft(Guid DraftId) : IQuery<ScanDraftDto>;

public sealed class GetScanDraftValidator : AbstractValidator<GetScanDraft>
{
    public GetScanDraftValidator() => RuleFor(query => query.DraftId).NotEmpty();
}

/// <summary>Grenzen der Übersichten.</summary>
internal static class ScanDraftListLimits
{
    /// <summary>Höchstens so viele offene Listen je Benutzer (fünf freie Funktionen und die angenommenen Etappen).</summary>
    public const int MaxOwnDrafts = 50;

    /// <summary>Präfixe der Rechte, die die App kennen muss.</summary>
    public static readonly string[] DevicePrefixes = [WmsScannerPermissions.DevicePrefix, "warehouse.wms.tracking."];
}

public sealed class GetScannerContextHandler(
    IScanDraftRepository drafts,
    IWarehouseNames names,
    IWmsUserSettings userSettings,
    WmsScannerSettings settings,
    ICurrentUser currentUser) : IQueryHandler<GetScannerContext, ScannerContextDto>
{
    public async Task<Result<ScannerContextDto>> Handle(GetScannerContext request, CancellationToken cancellationToken)
    {
        var user = ScanDraftAccess.UserWith(currentUser, WmsScannerPermissions.View);
        if (user.IsFailed)
        {
            return user.ToResult<ScannerContextDto>();
        }

        var name = (await names.GetUsersAsync([user.Value], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var setting = await userSettings.GetAsync(user.Value, cancellationToken).ConfigureAwait(false);
        var permissions = currentUser.Permissions
            .Where(permission => ScanDraftListLimits.DevicePrefixes.Any(prefix => permission.StartsWith(prefix, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .ToList();
        var open = await ScanDraftSummaries.ForUserAsync(drafts, user.Value, cancellationToken).ConfigureAwait(false);

        return new ScannerContextDto(
            name?.DisplayName ?? currentUser.UserName ?? string.Empty,
            name?.AbacusNumber,
            setting?.OrderGroup ?? string.Empty,
            permissions,
            settings.EnvironmentLabel ?? string.Empty,
            open);
    }
}

public sealed class GetScanDraftHandler(IScanDraftRepository drafts, IScanDraftViews views, ICurrentUser currentUser)
    : IQueryHandler<GetScanDraft, ScanDraftDto>
{
    public async Task<Result<ScanDraftDto>> Handle(GetScanDraft request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = ScanDraftAccess.UserWith(currentUser, WmsScannerPermissions.View);
        if (user.IsFailed)
        {
            return user.ToResult<ScanDraftDto>();
        }

        var draft = await ScanDraftAccess.OwnDraftAsync(drafts, request.DraftId, user.Value, cancellationToken).ConfigureAwait(false);
        if (draft.IsFailed)
        {
            return draft.ToResult<ScanDraftDto>();
        }

        return await views.BuildAsync(draft.Value, null, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Übersicht der offenen Listen eines Benutzers (ohne Zeilen zu laden).</summary>
internal static class ScanDraftSummaries
{
    public static async Task<IReadOnlyList<ScanDraftSummaryDto>> ForUserAsync(
        IScanDraftRepository drafts,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var (items, _) = await drafts.SearchOpenAsync(null, userId, 0, ScanDraftListLimits.MaxOwnDrafts, cancellationToken).ConfigureAwait(false);
        return [.. items.Select(Summary)];
    }

    public static ScanDraftSummaryDto Summary(ScanDraft draft) =>
        new(draft.Id.Value, draft.Function, draft.TaskId, draft.LineCount, draft.UpdatedAt);
}
