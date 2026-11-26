using Helios.Modules.Invoice.Application.Ledger;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Invoice.Api;

/// <summary>
/// Übergabe der Rechnungen an die Buchhaltung für Administratoren (Entwurf Rechnung 4.13, 8.4): die
/// Liste der Übergabesätze und das erneute Einstellen. Rechte prüfen die Handler. Den Übergabesatz
/// selbst, das Bestätigen und das Melden eines Fehlers ruft nur die Schnittstelle über <c>ISender</c>.
/// </summary>
[Route("api/v1/invoice/ledger")]
public sealed class InvoiceLedgerController(ISender sender) : ApiController(sender)
{
    /// <summary>Die Übergabesätze, älteste zuerst; ohne <paramref name="state"/> alle.</summary>
    [HttpGet("exports", Name = "InvoiceLedger.ListExports")]
    [ProducesResponseType<PagedResult<LedgerExportDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListExports(
        [FromQuery] LedgerExportState? state,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListLedgerExports(state, page ?? 1, pageSize ?? ListLedgerExports.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Stellt eine im Nachbau abgeschlossene Rechnung erneut zur Übergabe ein.</summary>
    [HttpPost("exports/{invoiceId:guid}/requeue", Name = "InvoiceLedger.Requeue")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Requeue(Guid invoiceId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new RequeueLedgerExport(invoiceId), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
