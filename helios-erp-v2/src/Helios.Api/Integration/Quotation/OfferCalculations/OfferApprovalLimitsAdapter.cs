using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.Primitives;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferCalculations;

/// <summary>
/// Adapter des Ports <see cref="IOfferApprovalLimits"/> (Offerte → Systemverwaltung,
/// Freigabegrenze; Geschäftskern-Vertrag M-4): fragt <see cref="GetApprovalLimit"/> mit dem Modul
/// «Offerte» (Altsystem Anwendung 78) über MediatR ab und reicht Fehler unverändert durch. Ob die
/// Grenze reicht, entscheidet die Offerte.
/// </summary>
internal sealed class OfferApprovalLimitsAdapter(ISender sender) : IOfferApprovalLimits
{
    public bool IsAvailable => true;

    public async Task<Result<decimal?>> GetLimitAsync(Guid userId, Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetApprovalLimit(
                UserId.From(userId),
                ApprovalModule.Quotation,
                departmentId is { } id ? DepartmentId.From(id) : null),
            cancellationToken);

        return result.IsFailed
            ? Result.Fail<decimal?>(result.Errors)
            : Result.Ok(result.Value.Amount);
    }
}
