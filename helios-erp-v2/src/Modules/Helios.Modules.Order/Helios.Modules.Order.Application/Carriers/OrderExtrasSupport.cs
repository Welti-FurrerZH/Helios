using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Carriers;

/// <summary>
/// Gemeinsame Prüfungen der Zusatzreiter (Paket 7: Verkehrsträger, Agenten, Schadenfälle, Papiere):
/// Lesen verlangt <see cref="OrderPermissions.View"/>; Ändern verlangt <see cref="IOrderAccessGuard"/>
/// (Recht <see cref="OrderPermissions.Edit"/>, Dossier und Kunde nicht gesperrt, R-33, R-34).
/// </summary>
internal static class OrderExtrasSupport
{
    public static NotFoundError OrderNotFound(Guid id) => new("Auftrag", id);

    public static NotFoundError CarrierNotFound(Guid id) => new("Verkehrsträger", id);

    public static NotFoundError ClaimNotFound(Guid id) => new("Schadenfall", id);

    public static NotFoundError TaskNotFound(Guid id) => new("Etappe", id);

    public static ConflictError Changed(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>Lädt den Auftrag zum Lesen (Recht <see cref="OrderPermissions.View"/>).</summary>
    public static async Task<Result<OrderEntry>> LoadReadableAsync(
        IOrderEntryRepository orders,
        ICurrentUser currentUser,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var permission = EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await orders.GetByIdAsync(OrderEntryId.From(orderId), cancellationToken).ConfigureAwait(false);
        return order is null ? Result.Fail<OrderEntry>(OrderNotFound(orderId)) : Result.Ok(order);
    }

    /// <summary>Lädt den Auftrag zum Ändern: Recht, Dossier und Kunde nicht gesperrt (über den Wächter).</summary>
    public static async Task<Result<OrderEntry>> LoadEditableAsync(
        IOrderEntryRepository orders,
        IOrderAccessGuard guard,
        ICurrentUser currentUser,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var permission = EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await orders.GetByIdAsync(OrderEntryId.From(orderId), cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail<OrderEntry>(OrderNotFound(orderId));
        }

        var editable = await guard.EnsureEditableAsync(order, cancellationToken).ConfigureAwait(false);
        return editable.IsFailed ? Result.Fail<OrderEntry>(editable.Errors) : Result.Ok(order);
    }

    /// <summary>Ob der Benutzer den Auftrag ändern darf (für die Anzeige; ändert nichts).</summary>
    public static async Task<bool> IsEditableAsync(IOrderAccessGuard guard, ICurrentUser currentUser, OrderEntry order, CancellationToken cancellationToken) =>
        currentUser.HasPermission(OrderPermissions.Edit)
        && (await guard.EnsureEditableAsync(order, cancellationToken).ConfigureAwait(false)).IsSuccess;

    /// <summary>Hat der Wert höchstens zwei Nachkommastellen?</summary>
    public static bool HasTwoDecimals(decimal value) => decimal.Round(value, OrderValues.QuantityScale) == value;

    /// <summary>Mass (Volumen, Gewicht): 0 bis <see cref="OrderValues.QuantityMax"/>, höchstens zwei Stellen.</summary>
    public static bool IsMeasure(decimal value) => value >= 0m && value <= OrderValues.QuantityMax && HasTwoDecimals(value);

    /// <summary>Betrag: 0 bis <see cref="OrderValues.MoneyMax"/>, höchstens zwei Stellen.</summary>
    public static bool IsAmount(decimal value) => value >= 0m && value <= OrderValues.MoneyMax && HasTwoDecimals(value);

    public const string MeasureMessage = "Bitte eine Zahl ab 0 mit höchstens zwei Nachkommastellen eingeben.";
    public const string CountMessage = "Bitte eine ganze Zahl ab 0 eingeben.";
    public const string AmountMessage = "Bitte einen Betrag ab 0 mit höchstens zwei Nachkommastellen eingeben.";
    public const string TypeMessage = "Bitte einen gültigen Wert wählen.";

    public static string TooLong(int maxLength) => $"Höchstens {maxLength} Zeichen.";
}

/// <summary>Prüft die Eingaben eines Verkehrsträgers (Reiter «International»).</summary>
public sealed class OrderCarrierDataValidator : AbstractValidator<OrderCarrierData>
{
    public OrderCarrierDataValidator()
    {
        const int Text = OrderCarrier.TextMaxLength;
        RuleFor(data => data.SortOrder).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.CountMessage);
        RuleFor(data => data.CarrierTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.TypeMessage);
        RuleFor(data => data.PieceCount).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.CountMessage);
        RuleFor(data => data.LiftvanCount).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.CountMessage);
        RuleFor(data => data.SkyboxCount).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.CountMessage);
        RuleFor(data => data.VolumeM3).Must(OrderExtrasSupport.IsMeasure).WithMessage(OrderExtrasSupport.MeasureMessage);
        RuleFor(data => data.VolumeCuft).Must(OrderExtrasSupport.IsMeasure).WithMessage(OrderExtrasSupport.MeasureMessage);
        RuleFor(data => data.WeightKg).Must(OrderExtrasSupport.IsMeasure).WithMessage(OrderExtrasSupport.MeasureMessage);
        RuleFor(data => data.WeightLbs).Must(OrderExtrasSupport.IsMeasure).WithMessage(OrderExtrasSupport.MeasureMessage);
        RuleFor(data => data.WeightCuft).Must(OrderExtrasSupport.IsMeasure).WithMessage(OrderExtrasSupport.MeasureMessage);
        RuleFor(data => data.Duration).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.Airline).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.ShipName).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.Awb).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.BillOfLadingNo).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.SealNo).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.ContainerNo).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.EtsCity).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.EtaCity).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.ChargeableWeightText).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
        RuleFor(data => data.MotorVehicleText).MaximumLength(Text).WithMessage(OrderExtrasSupport.TooLong(Text));
    }
}
