using FluentResults;
using FluentValidation;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Customer.Application.Customers;

/// <summary>Angaben eines Kunden beim Anlegen und Ändern.</summary>
public sealed record CustomerInput
{
    /// <summary>
    /// Id der Kundenadresse (Modul Adressen). Pflicht beim Anlegen. Beim Ändern nur nötig, wenn
    /// der Kunde noch keine Adresse hat; eine vorhandene Adresse lässt sich nicht ersetzen.
    /// </summary>
    public Guid? AddressId { get; init; }

    /// <summary>
    /// Name und Vorname der Kundenadresse, wie die Adresssuche sie liefert
    /// (<c>AddressOptionDto.DisplayName</c>). Der Kunde führt eine Kopie für Liste und Suche;
    /// ohne Angabe bleibt die bisherige Kopie stehen.
    /// </summary>
    public string? AddressName { get; init; }

    /// <summary>Adressnummer der Kundenadresse (<c>AddressOptionDto.Number</c>); gilt zusammen mit <see cref="AddressName"/>.</summary>
    public int AddressNumber { get; init; }

    public Guid? InvoiceAddressId { get; init; }

    /// <summary>Abweichende Lieferadresse (Modul Adressen); leer = keine.</summary>
    public Guid? DeliveryAddressId { get; init; }

    /// <summary>Abweichende Abholadresse (Modul Adressen); leer = keine.</summary>
    public Guid? PickupAddressId { get; init; }

    public Guid? GroupId { get; init; }

    public int Priority { get; init; }

    /// <summary>Kundentyp: Nummer eines Werts der Typ-Gruppe 1003; 0 = keiner.</summary>
    public int TypeNumber { get; init; }

    public Guid? CurrencyId { get; init; }

    public Guid? SecondCurrencyId { get; init; }

    public Guid? BankId { get; init; }

    /// <summary>«Preisliste»: Id einer Preisliste der Maske «Artikelpreise»; leer = keine.</summary>
    public Guid? PriceListId { get; init; }

    /// <summary>
    /// Preisliste als Schlüssel des Altsystems; die Maske gibt den gelesenen Wert unverändert
    /// zurück. Ändert sich <see cref="PriceListId"/>, entfällt der Schlüssel.
    /// </summary>
    public int? PriceListLegacyId { get; init; }

    /// <summary>Kontierungsvorschlag: Nummer eines Werts der Typ-Gruppe 1206.</summary>
    public int AccountProposalNumber { get; init; } = CustomerEntry.DefaultAccountProposal;

    public Guid? DepartmentId { get; init; }

    /// <summary>Zahlungskondition: Nummer eines Werts der Typ-Gruppe 1273; 0 = keine.</summary>
    public int PaymentTermNumber { get; init; }

    public decimal DiscountPercent { get; init; }

    public int WarehouseInvoicingPeriod { get; init; } = CustomerEntry.DefaultInvoicingPeriod;

    public int RentalInvoicingPeriod { get; init; } = CustomerEntry.DefaultInvoicingPeriod;

    /// <summary>
    /// «Aktiv». Nur ein Administrator ändert das Kennzeichen: Beim Anlegen gilt für alle anderen
    /// die Vorgabe (aktiv), beim Ändern muss der Wert dem gespeicherten entsprechen.
    /// </summary>
    public bool IsActive { get; init; } = true;

    public DateOnly? InactiveFrom { get; init; }

    /// <summary>«Kunde gesperrt».</summary>
    public bool IsBlocked { get; init; }

    public string? Remarks { get; init; }

    /// <summary>Kostenstelle; die Maske gibt den gelesenen Wert unverändert zurück.</summary>
    public string? CostCenter { get; init; }

    /// <summary>Bewilligungen: Nummern von Werten der Typ-Gruppe 1047.</summary>
    public IReadOnlyList<int> LicenseTypeNumbers { get; init; } = [];
}

/// <summary>Prüft die Angaben eines Kunden, soweit sie ohne Datenzugriff zu beurteilen sind.</summary>
public sealed class CustomerInputValidator : AbstractValidator<CustomerInput>
{
    public CustomerInputValidator()
    {
        RuleFor(input => input.AddressId)
            .Must(id => id != Guid.Empty).WithMessage("Die Kundenadresse ist keine gültige Id.");
        RuleFor(input => input.AddressName).MaximumLength(CustomerEntry.NameMaxLength);
        RuleFor(input => input.AddressNumber)
            .GreaterThanOrEqualTo(0).WithMessage("Die Adressnummer darf nicht negativ sein.");
        RuleFor(input => input.InvoiceAddressId)
            .Must(id => id != Guid.Empty).WithMessage("Die Rechnungsadresse ist keine gültige Id.");
        RuleFor(input => input.DeliveryAddressId)
            .Must(id => id != Guid.Empty).WithMessage("Die Lieferadresse ist keine gültige Id.");
        RuleFor(input => input.PickupAddressId)
            .Must(id => id != Guid.Empty).WithMessage("Die Abholadresse ist keine gültige Id.");
        RuleFor(input => input.GroupId)
            .Must(id => id != Guid.Empty).WithMessage("Die Kundengruppe ist keine gültige Id.");
        RuleFor(input => input.CurrencyId)
            .Must(id => id != Guid.Empty).WithMessage("Die Währung ist keine gültige Id.");
        RuleFor(input => input.SecondCurrencyId)
            .Must(id => id != Guid.Empty).WithMessage("Die zweite Währung ist keine gültige Id.");
        RuleFor(input => input.BankId)
            .Must(id => id != Guid.Empty).WithMessage("Die Bank ist keine gültige Id.");
        RuleFor(input => input.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage("Der Bereich ist keine gültige Id.");
        RuleFor(input => input.Priority)
            .GreaterThanOrEqualTo(0).WithMessage("Die Priorität darf nicht negativ sein.");
        RuleFor(input => input.TypeNumber)
            .GreaterThanOrEqualTo(0).WithMessage("Der Kundentyp darf nicht negativ sein.");
        RuleFor(input => input.AccountProposalNumber)
            .GreaterThanOrEqualTo(0).WithMessage("Der Kontierungsvorschlag darf nicht negativ sein.");
        RuleFor(input => input.PaymentTermNumber)
            .GreaterThanOrEqualTo(0).WithMessage("Die Zahlungskondition darf nicht negativ sein.");
        RuleFor(input => input.PriceListId)
            .Must(id => id != Guid.Empty).WithMessage("Die Preisliste ist keine gültige Id.");
        RuleFor(input => input.PriceListLegacyId)
            .Must(id => id is null or > 0).WithMessage("Die Preisliste ist kein gültiger Schlüssel.");
        RuleFor(input => input.DiscountPercent)
            .InclusiveBetween(0m, 100m).WithMessage(CustomerSupport.DiscountRangeMessage);
        RuleFor(input => input.WarehouseInvoicingPeriod)
            .GreaterThanOrEqualTo(0).WithMessage("Die Abrechnungsperiode (Lager) darf nicht negativ sein.");
        RuleFor(input => input.RentalInvoicingPeriod)
            .GreaterThanOrEqualTo(0).WithMessage("Die Abrechnungsperiode (Miete) darf nicht negativ sein.");
        RuleFor(input => input.Remarks).MaximumLength(CustomerEntry.RemarksMaxLength);
        RuleFor(input => input.CostCenter).MaximumLength(CustomerEntry.CostCenterMaxLength);
        RuleFor(input => input.LicenseTypeNumbers)
            .Must(numbers => numbers is null || numbers.All(number => number > 0))
            .WithMessage("Eine Bewilligung ist kein gültiger Typ.");
    }
}

/// <summary>Meldungen, die Handler und Tests gemeinsam kennen.</summary>
public static class CustomerRules
{
    public const string ActiveOnlyByAdministratorMessage =
        "Das Kennzeichen «Aktiv» eines Kunden darf nur ein Administrator ändern.";
}

internal static class CustomerSupport
{
    public const string AddressRequiredMessage = "Bitte eine Kundenadresse wählen.";
    public const string DiscountRangeMessage = "Der Rabatt muss zwischen 0 und 100 Prozent liegen.";

    /// <summary>Vorgabe für «Aktiv» bei einem neuen Kunden (wie <c>usp_CUST_NewCustomer</c>).</summary>
    public const bool DefaultIsActive = true;

    /// <summary>Ob der Benutzer das Kennzeichen «Aktiv» ändern darf: nur ein Administrator.</summary>
    public static bool MayChangeActive(ICurrentUser currentUser) =>
        currentUser.HasPermission(CustomerPermissions.Administrator);

    public static ForbiddenError ActiveOnlyByAdministrator() => new(CustomerRules.ActiveOnlyByAdministratorMessage);

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Der Kunde wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError CustomerNotFound(Guid id) => new("Kunde", id);

    public static BusinessRuleError GroupUnknown() =>
        new("Die gewählte Kundengruppe gibt es nicht (mehr). Bitte eine andere wählen.");

    /// <summary>Die änderbaren Angaben der Eingabe in der Form der Domäne.</summary>
    public static CustomerData ToData(CustomerInput input) =>
        new()
        {
            InvoiceAddressId = input.InvoiceAddressId,
            DeliveryAddressId = input.DeliveryAddressId,
            PickupAddressId = input.PickupAddressId,
            GroupId = input.GroupId is { } groupId ? CustomerGroupId.From(groupId) : null,
            Priority = input.Priority,
            TypeNumber = input.TypeNumber,
            CurrencyId = input.CurrencyId,
            SecondCurrencyId = input.SecondCurrencyId,
            BankId = input.BankId,
            PriceListId = input.PriceListId,
            PriceListLegacyId = input.PriceListLegacyId,
            AccountProposalNumber = input.AccountProposalNumber,
            DepartmentId = input.DepartmentId,
            PaymentTermNumber = input.PaymentTermNumber,
            DiscountPercent = input.DiscountPercent,
            WarehouseInvoicingPeriod = input.WarehouseInvoicingPeriod,
            RentalInvoicingPeriod = input.RentalInvoicingPeriod,
            IsActive = input.IsActive,
            InactiveFrom = input.InactiveFrom,
            IsBlocked = input.IsBlocked,
            Remarks = input.Remarks,
            CostCenter = input.CostCenter,
            LicenseTypeNumbers = input.LicenseTypeNumbers ?? [],
        };

    /// <summary>
    /// Prüft, ob es die Kundengruppe der Eingabe gibt. Geprüft wird nur eine neu gewählte Gruppe:
    /// Der Verweis eines bestehenden Kunden auf eine inzwischen gelöschte Gruppe bleibt wie im
    /// Altsystem stehen und verhindert das Speichern anderer Felder nicht.
    /// </summary>
    public static async Task<BusinessRuleError?> FindGroupProblemAsync(
        ICustomerGroupRepository groups,
        Guid? wanted,
        CustomerGroupId? current,
        CancellationToken cancellationToken)
    {
        if (wanted is not { } groupId || current?.Value == groupId)
        {
            return null;
        }

        return await groups.ExistsAsync(CustomerGroupId.From(groupId), cancellationToken) ? null : GroupUnknown();
    }
}
