using FluentValidation;
using Helios.Modules.Order.Application.Carriers;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Claims;

/// <summary>
/// Ein Schadenfall des Auftrags (Reiter «Schadenfall», Entwurf Auftrag 2.2, 3.6; Altsystem
/// <c>tblOrderClaim</c>) mit seinem Journal (nur lesbar, entsteht nach R-40).
/// </summary>
public sealed record OrderClaimDto
{
    public required Guid Id { get; init; }

    public required Guid OrderId { get; init; }

    /// <summary>
    /// «Nr.» der Liste: laufende Nummer im Auftrag in der Reihenfolge der Erfassung (das Original
    /// zeigt den Datenbankschlüssel <c>intOrderClaimID</c>; der Nachbau hat keinen solchen Zähler).
    /// </summary>
    public required int Number { get; init; }

    public required int? LegacyId { get; init; }

    /// <summary>Versionsmarke: beim Ändern und Löschen mitgeben.</summary>
    public required uint Version { get; init; }

    /// <summary>«Referenz Versicherung».</summary>
    public required string InsuranceReferenceNo { get; init; }

    /// <summary>«Schadensart», Typ 1335.</summary>
    public required int ClaimTypeNumber { get; init; }

    /// <summary>«Verursacher», Typ 1338.</summary>
    public required int OriginatorNumber { get; init; }

    /// <summary>«Versicherungsart», Typ 1428.</summary>
    public required int InsuranceTypeNumber { get; init; }

    /// <summary>«Selbstbehalt», Typ 1431.</summary>
    public required int FranchiseTypeNumber { get; init; }

    /// <summary>«Deckung», Typ 1435.</summary>
    public required int CoverageTypeNumber { get; init; }

    /// <summary>«Eingang Schadensfall».</summary>
    public required DateOnly? ClaimDate { get; init; }

    /// <summary>«Versicherungssumme».</summary>
    public required decimal InsuranceSum { get; init; }

    /// <summary>«Schadenshöhe».</summary>
    public required decimal ClaimAmount { get; init; }

    /// <summary>«Vergütung Versicherung».</summary>
    public required decimal Compensation { get; init; }

    /// <summary>«Auszahlungsdatum».</summary>
    public required DateOnly? PaymentDate { get; init; }

    /// <summary>«Auszahlung».</summary>
    public required decimal ClaimPayment { get; init; }

    /// <summary>«Datum Status».</summary>
    public required DateOnly? StatusDate { get; init; }

    /// <summary>«Status Schadensfall», Typ 1342.</summary>
    public required int StatusNumber { get; init; }

    /// <summary>«Beschreibung», reiner Text.</summary>
    public required string Description { get; init; }

    /// <summary>Das Journal in der Reihenfolge der Entstehung.</summary>
    public required IReadOnlyList<OrderClaimJournalEntryDto> Journal { get; init; }
}

/// <summary>Ein Eintrag des Journals (Raster <c>dgrOrderClaimJournal</c>).</summary>
public sealed record OrderClaimJournalEntryDto(
    Guid Id,
    int Sequence,
    DateOnly? StatusDate,
    int StatusNumber,
    DateOnly? PaymentDate,
    decimal ClaimPayment);

/// <summary>Die Schadenfälle eines Auftrags.</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="IsEditable">Der Benutzer darf ändern: Recht, Dossier und Kunde nicht gesperrt (R-33, R-34).</param>
/// <param name="Claims">Die Schadenfälle in der Reihenfolge der Erfassung.</param>
public sealed record OrderClaimListDto(Guid OrderId, bool IsEditable, IReadOnlyList<OrderClaimDto> Claims);

/// <summary>Prüft die Eingaben eines Schadenfalls.</summary>
public sealed class OrderClaimDataValidator : AbstractValidator<OrderClaimData>
{
    public OrderClaimDataValidator()
    {
        RuleFor(data => data.InsuranceReferenceNo).MaximumLength(OrderClaim.ReferenceMaxLength).WithMessage(OrderExtrasSupport.TooLong(OrderClaim.ReferenceMaxLength));
        RuleFor(data => data.Description).MaximumLength(OrderClaim.DescriptionMaxLength).WithMessage(OrderExtrasSupport.TooLong(OrderClaim.DescriptionMaxLength));
        RuleFor(data => data.ClaimTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.TypeMessage);
        RuleFor(data => data.OriginatorNumber).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.TypeMessage);
        RuleFor(data => data.InsuranceTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.TypeMessage);
        RuleFor(data => data.FranchiseTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.TypeMessage);
        RuleFor(data => data.CoverageTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.TypeMessage);
        RuleFor(data => data.StatusNumber).GreaterThanOrEqualTo(0).WithMessage(OrderExtrasSupport.TypeMessage);
        RuleFor(data => data.InsuranceSum).Must(OrderExtrasSupport.IsAmount).WithMessage(OrderExtrasSupport.AmountMessage);
        RuleFor(data => data.ClaimAmount).Must(OrderExtrasSupport.IsAmount).WithMessage(OrderExtrasSupport.AmountMessage);
        RuleFor(data => data.Compensation).Must(OrderExtrasSupport.IsAmount).WithMessage(OrderExtrasSupport.AmountMessage);
        RuleFor(data => data.ClaimPayment).Must(OrderExtrasSupport.IsAmount).WithMessage(OrderExtrasSupport.AmountMessage);
    }
}

internal static class OrderClaimMapping
{
    /// <param name="claim">Der Schadenfall.</param>
    /// <param name="position">Laufende Nummer im Auftrag (1, 2, …).</param>
    public static OrderClaimDto ToDto(this OrderClaim claim, int position) =>
        new()
        {
            Id = claim.Id.Value,
            OrderId = claim.OrderId.Value,
            Number = position,
            LegacyId = claim.LegacyId,
            Version = claim.Version,
            InsuranceReferenceNo = claim.InsuranceReferenceNo,
            ClaimTypeNumber = claim.ClaimTypeNumber,
            OriginatorNumber = claim.OriginatorNumber,
            InsuranceTypeNumber = claim.InsuranceTypeNumber,
            FranchiseTypeNumber = claim.FranchiseTypeNumber,
            CoverageTypeNumber = claim.CoverageTypeNumber,
            ClaimDate = claim.ClaimDate,
            InsuranceSum = claim.InsuranceSum,
            ClaimAmount = claim.ClaimAmount,
            Compensation = claim.Compensation,
            PaymentDate = claim.PaymentDate,
            ClaimPayment = claim.ClaimPayment,
            StatusDate = claim.StatusDate,
            StatusNumber = claim.StatusNumber,
            Description = claim.Description,
            Journal = claim.OrderedJournal
                .Select(entry => new OrderClaimJournalEntryDto(entry.Id.Value, entry.Sequence, entry.StatusDate, entry.StatusNumber, entry.PaymentDate, entry.ClaimPayment))
                .ToList(),
        };
}
