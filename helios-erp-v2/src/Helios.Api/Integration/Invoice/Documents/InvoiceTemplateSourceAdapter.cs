using FluentResults;
using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Invoice.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Invoice.Documents;

// Adapter der Ports P-R8 der Rechnung (Entwurf Rechnung 6.1): Druckvorlagen und Drucklayout aus dem
// Modul Dokumente, Mailtext aus der Maske «Mailtext». Sie entsprechen den Adaptern der Offerte
// (Integration/Quotation/OfferPrinting/). Die Ablage des PDF (IInvoiceDocumentArchive) hat keinen
// Adapter: Die Dokumentablage (Vertrag V-12) ist nicht gebaut; es gilt die Ersatz-Umsetzung.

/// <summary>
/// Adapter des Ports <see cref="IInvoiceTemplateSource"/> (Rechnung → Dokumente): Druckvorlagen über
/// <see cref="ListTemplateOptions"/> und <see cref="GetTemplateContent"/>. Eine Fachregel enthält er
/// nicht: Welche Vorlagen zur Verwendung «Rechnung» gehören und welcher Text bei fehlender
/// Übersetzung gilt, entscheidet das Modul Dokumente.
/// </summary>
internal sealed class InvoiceTemplateSourceAdapter(ISender sender) : IInvoiceTemplateSource
{
    /// <summary>Verwendung «Rechnung» (<c>TemplateUsageCodes.Invoice</c>).</summary>
    internal const string InvoiceUsage = "invoice";

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<InvoiceTemplateOption>>> ListAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        var options = await sender.Send(new ListTemplateOptions(InvoiceUsage, departmentId), cancellationToken);
        if (options.IsFailed)
        {
            return Result.Fail<IReadOnlyList<InvoiceTemplateOption>>(options.Errors);
        }

        IReadOnlyList<InvoiceTemplateOption> result = options.Value
            .Select(option => new InvoiceTemplateOption(option.Id, option.Name, option.DepartmentId, option.Usage))
            .ToList();
        return Result.Ok(result);
    }

    /// <inheritdoc />
    public async Task<Result<InvoiceTemplateContent>> GetContentAsync(Guid templateId, string language, CancellationToken cancellationToken)
    {
        var content = await sender.Send(new GetTemplateContent(templateId, language), cancellationToken);
        if (content.IsFailed)
        {
            return Result.Fail<InvoiceTemplateContent>(content.Errors);
        }

        var value = content.Value;
        return Result.Ok(new InvoiceTemplateContent(
            value.Id,
            value.Name,
            value.Usage,
            value.Language,
            value.Body,
            value.Advertisement,
            value.Footer,
            value.Closing,
            value.MailTextId));
    }
}
