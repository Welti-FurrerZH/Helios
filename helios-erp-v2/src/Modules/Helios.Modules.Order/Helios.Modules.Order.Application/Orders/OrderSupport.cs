using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Orders;

/// <summary>
/// Recht «Administrator» der Systemverwaltung. Nur damit läuft der Abgleich mit der Offerte auf
/// Verlangen (Vertrag 2.4, <c>ReconcileQuotationLinks</c>); der tägliche Hintergrunddienst (V-09)
/// verlangt für seinen Systembenutzer dasselbe Recht.
/// </summary>
public static class OrderAdministratorPermission
{
    /// <summary>Schlüssel des Rechts.</summary>
    public const string Key = "system.administrator";
}

/// <summary>Meldungen des Kopfs, die Validatoren, Befehle und Tests gemeinsam verwenden.</summary>
public static class OrderMessages
{
    public const string CustomerRequired = "Bitte einen Kunden (Debitor) wählen.";
    public const string DepartmentRequired = "Bitte einen Bereich wählen.";
    public const string OrderDateRequired = "Bitte das Auftragsdatum eingeben.";
    public const string DossierRequired = "Ein Auftrag entsteht im Dossier: Bitte zuerst das Dossier wählen.";
    public const string TargetDepartmentRequired = "Bitte den Bereich angeben, in den kopiert wird.";
    public const string TargetDossierRequired = "Bitte das Dossier angeben, in das verschoben wird.";
    public const string LimitInvalid = "Die Höchstzahl muss zwischen 1 und 10'000 liegen.";
    public const string TypeInvalid = "Der Wert ist ungültig.";
    public const string OtherDepartmentNotSupported =
        "Ein Auftrag lässt sich vorerst nur im selben Bereich kopieren; das Kopieren in einen anderen Bereich folgt nach dem Entscheid zu den Referenzaufträgen.";
    public const string NotDeletable =
        "Der Auftrag lässt sich nicht löschen: Mindestens eine Etappe ist bereitgestellt, disponiert oder weiter (Status ab 17).";
}

/// <summary>Regelnamen der Fehler des Kopfs (<c>order.&lt;bereich&gt;.&lt;regel&gt;</c>, Entwurf 8.2).</summary>
internal static class OrderRules
{
    public const string DossierRequired = "order.order.dossier_required";
    public const string DossierLocked = "order.order.dossier_locked";
    public const string DossierDeleted = "order.order.dossier_deleted";
    public const string CustomerRequired = "order.order.customer_required";
    public const string CustomerBlocked = "order.order.customer_blocked";
    public const string CustomerInactive = "order.order.customer_inactive";
    public const string TargetDossierLocked = "order.order.target_dossier_locked";
    public const string NotDeletable = "order.order.not_deletable";
    public const string OtherDepartmentNotSupported = "order.copy.other_department_not_supported";
}

/// <summary>Kurznamen der Ports im Regelnamen von <c>IntegrationErrors.Unavailable</c> (Port ohne «I», snake_case).</summary>
internal static class OrderPortNames
{
    public const string DossierDirectory = "dossier_directory";
    public const string DepartmentDirectory = "department_directory";
}

/// <summary>
/// Prüft die Angaben des Kopfs beim «Speichern». Die Feldnamen beginnen mit «Data.», z. B.
/// «Data.Title». Die Domäne prüft dieselben Grenzen nochmals (<c>OrderEntry.Update</c>).
/// </summary>
public sealed class OrderHeaderDataValidator : AbstractValidator<OrderHeaderData>
{
    public OrderHeaderDataValidator()
    {
        RuleFor(data => data.OrderDate).NotEqual(default(DateOnly)).WithMessage(OrderMessages.OrderDateRequired);

        // Kunde Pflicht beim Anlegen und Ändern (Entwurf 3.2, Fussnote 2).
        RuleFor(data => data.CustomerId).Must(id => id is { } value && value != Guid.Empty).WithMessage(OrderMessages.CustomerRequired);

        RuleFor(data => data.Title).MaximumLength(OrderEntry.TitleMaxLength);
        RuleFor(data => data.CustomerReference).MaximumLength(OrderEntry.CustomerReferenceMaxLength);
        RuleFor(data => data.ResponsiblePerson).MaximumLength(OrderEntry.ResponsiblePersonMaxLength);
        RuleFor(data => data.Contact1).MaximumLength(OrderEntry.ContactMaxLength);
        RuleFor(data => data.Contact2).MaximumLength(OrderEntry.ContactMaxLength);
        RuleFor(data => data.Phone1).MaximumLength(OrderEntry.PhoneMaxLength);
        RuleFor(data => data.Phone2).MaximumLength(OrderEntry.PhoneMaxLength);
        RuleFor(data => data.Mobile).MaximumLength(OrderEntry.PhoneMaxLength);
        RuleFor(data => data.InternalCostCenter).MaximumLength(OrderEntry.PhoneMaxLength);
        RuleFor(data => data.Email).MaximumLength(OrderEntry.EmailMaxLength);
        RuleFor(data => data.ObjectDescription).MaximumLength(OrderEntry.ObjectDescriptionMaxLength);
        RuleFor(data => data.Volume).MaximumLength(OrderEntry.VolumeMaxLength);
        RuleFor(data => data.InternalNotes).MaximumLength(OrderValues.NotesMaxLength);

        RuleFor(data => data.OrderTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OrderMessages.TypeInvalid);
        RuleFor(data => data.ContactTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OrderMessages.TypeInvalid);
        RuleFor(data => data.DeliveryTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OrderMessages.TypeInvalid);
        RuleFor(data => data.PaymentTermNumber).GreaterThanOrEqualTo(0).WithMessage(OrderMessages.TypeInvalid);
        RuleFor(data => data.CleaningStatusNumber).GreaterThanOrEqualTo(0).WithMessage(OrderMessages.TypeInvalid);
    }
}

internal static class OrderSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static NotFoundError OrderNotFound(Guid id) => new("Auftrag", id);

    public static NotFoundError DossierNotFound(Guid id) => new("Dossier", id);

    public static NotFoundError CustomerNotFound(Guid id) => new("Kunde", id);

    public static NotFoundError DepartmentNotFound(Guid id) => new("Bereich", id);

    public static ConflictError OrderChanged() =>
        new("Der Auftrag wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>Eine leere Id gilt als «nicht angegeben».</summary>
    public static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    public static int Page(int page) => Math.Max(1, page);

    public static int PageSize(int pageSize) =>
        pageSize < 1 ? PagedQuery.DefaultPageSize : Math.Min(pageSize, PagedQuery.MaxPageSize);
}
