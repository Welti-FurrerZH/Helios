using FluentResults;
using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Quotation.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPrinting;

/// <summary>
/// Adapter des Ports <see cref="IOfferTemplateSource"/> (Offerte → Dokumente; Geschäftskern-Vertrag
/// M-4): <see cref="ListTemplateOptions"/> mit Verwendung «quotation» und dem Bereich der Offerte,
/// <see cref="GetTemplateContent"/> in der Sprache des Dokuments.
/// </summary>
internal sealed class OfferTemplateSourceAdapter(ISender sender) : IOfferTemplateSource
{
    /// <summary>Verwendung der Offerte im Modul Dokumente (<c>TemplateUsageCodes.Quotation</c>).</summary>
    private const string QuotationUsage = "quotation";

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<OfferTemplateOption>>> ListAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        var options = await sender.Send(new ListTemplateOptions(QuotationUsage, departmentId), cancellationToken);
        if (options.IsFailed)
        {
            return Result.Fail<IReadOnlyList<OfferTemplateOption>>(options.Errors);
        }

        IReadOnlyList<OfferTemplateOption> result = options.Value
            .Select(option => new OfferTemplateOption(
                option.Id,
                option.Name,
                option.DepartmentId,
                option.Usage,
                HasContract: option.ContractBlockId is { } block && block != Guid.Empty))
            .ToList();
        return Result.Ok(result);
    }

    /// <inheritdoc />
    public async Task<Result<OfferTemplateContent>> GetContentAsync(Guid templateId, string language, CancellationToken cancellationToken)
    {
        var content = await sender.Send(new GetTemplateContent(templateId, language), cancellationToken);
        if (content.IsFailed)
        {
            return Result.Fail<OfferTemplateContent>(content.Errors);
        }

        var value = content.Value;
        return Result.Ok(new OfferTemplateContent(
            value.Id,
            value.Name,
            value.Usage,
            value.Language,
            value.Body,
            value.Advertisement,
            value.Footer,
            value.Closing,
            value.MailTextId,
            value.MailTextBlockId,
            value.ContractId,
            value.ContractBlockId));
    }
}
