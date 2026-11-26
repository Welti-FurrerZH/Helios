using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>Das PDF einer Offerte.</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="FileName">Vorgeschlagener Dateiname, z. B. «Muster Hans 3002026-1878.pdf».</param>
/// <param name="PageCount">Anzahl Seiten.</param>
/// <param name="Unresolved">Marken der Vorlage, die nicht ersetzt werden konnten (sie fehlen im PDF).</param>
/// <param name="Warnings">Hinweise: was beim Lesen fehlte und was an der Vorlage auffiel.</param>
public sealed record OfferPdf(byte[] Content, string FileName, int PageCount, IReadOnlyList<string> Unresolved, IReadOnlyList<string> Warnings);

/// <summary>Erzeugt das PDF einer Offerte mit einer Druckvorlage (benutzt von Vorschau und Mail, Paket 5).</summary>
public interface IOfferPdfBuilder
{
    /// <summary>Erzeugt das PDF. Prüft keine Rechte: Das tut die aufrufende Abfrage oder der Befehl.</summary>
    /// <returns>
    /// Das PDF; <c>NotFoundError</c> ohne Offerte oder Vorlage, <c>BusinessRuleError</c>, wenn die
    /// Vorlage nicht für Offerten bestimmt ist, das Modul Dokumente nicht angeschlossen ist oder das
    /// Dokument sich nicht darstellen lässt.
    /// </returns>
    Task<Result<OfferPdf>> BuildAsync(OfferId id, Guid templateId, CancellationToken ct);
}

/// <summary>
/// Erzeugt den Vertrag der Druckvorlage als zweites PDF zur Offerte (Original <c>LLQ:127-138</c>;
/// benutzt von Vorschau und, mit <c>AttachContract</c>, von der Mail, Paket 5).
/// </summary>
public interface IOfferContractPdfBuilder
{
    /// <summary>Erzeugt das PDF des Vertrags. Prüft keine Rechte.</summary>
    /// <returns>
    /// Das PDF; <c>null</c> (Erfolg), wenn die Druckvorlage keinen Vertrag nennt;
    /// <c>BusinessRuleError</c> mit Regel <see cref="OfferPrintErrors.ContractUnavailableRule"/>,
    /// wenn der genannte Vertrag gelöscht ist oder keinen Text hat; sonst die Fehler wie bei
    /// <see cref="IOfferPdfBuilder.BuildAsync"/>.
    /// </returns>
    Task<Result<OfferPdf?>> BuildContractAsync(OfferId id, Guid templateId, CancellationToken ct);
}

/// <summary>
/// Kette nach <c>docs/druck/druckgrundlage.md</c>: Druckmodell + Druckvorlage + Drucklayout →
/// <see cref="OfferPrintComposer"/> → <see cref="PrintDocument"/> → <see cref="IPdfRenderer"/>.
/// Stufe 2: Briefkopf und Seiteneinrichtung aus dem wirksamen Drucklayout der Vorlage
/// (leer = Vorgabe des Bereichs der Offerte, sonst der Firma); der Vertrag der Vorlage als zweites PDF.
/// </summary>
public sealed class OfferPdfBuilder(
    IOfferPrintModelLoader loader,
    IOfferTemplateSource templates,
    IOfferPrintLayoutSource layouts,
    IContractRepository contracts,
    IPdfRenderer renderer) : IOfferPdfBuilder, IOfferContractPdfBuilder
{
    /// <summary>Verwendungen, deren Vorlagen eine Offerte drucken darf (Register A-040).</summary>
    private static readonly string[] _usages = ["quotation", "general"];

    /// <inheritdoc />
    public async Task<Result<OfferPdf>> BuildAsync(OfferId id, Guid templateId, CancellationToken ct)
    {
        var prepared = await PrepareAsync(id, templateId, ct);
        if (prepared.IsFailed)
        {
            return Result.Fail<OfferPdf>(prepared.Errors);
        }

        var input = prepared.Value;
        var composition = OfferPrintComposer.Compose(input.Model, input.Template, input.Layout);
        return await RenderAsync(composition, OfferPrintComposer.FileName(input.Model), input.Warnings, ct);
    }

    /// <inheritdoc />
    public async Task<Result<OfferPdf?>> BuildContractAsync(OfferId id, Guid templateId, CancellationToken ct)
    {
        var prepared = await PrepareAsync(id, templateId, ct);
        if (prepared.IsFailed)
        {
            return Result.Fail<OfferPdf?>(prepared.Errors);
        }

        var input = prepared.Value;
        if (input.Content.ContractBlockId is not { } blockId || blockId == Guid.Empty)
        {
            return Result.Ok<OfferPdf?>(null);
        }

        var contract = await FindContractAsync(input.Content.ContractId, blockId, ct);
        var block = contract?.ActiveBlocks.FirstOrDefault(candidate => candidate.Id.Value == blockId);
        if (contract is null || block is null)
        {
            return Result.Fail<OfferPdf?>(OfferPrintErrors.ContractMissing(input.Content.Name));
        }

        var language = LanguageCode.TryParse(input.Model.Language, out var code) ? code : LanguageCode.Default;
        var text = block.TextIn(language).Text;
        if (RichText.IsEmpty(text))
        {
            return Result.Fail<OfferPdf?>(OfferPrintErrors.ContractEmpty(contract.Name));
        }

        var composition = OfferPrintComposer.ComposeContract(input.Model, input.Template, text, input.Layout);
        var pdf = await RenderAsync(composition, OfferPrintComposer.ContractFileName(input.Model), input.Warnings, ct);
        return pdf.IsFailed ? Result.Fail<OfferPdf?>(pdf.Errors) : Result.Ok<OfferPdf?>(pdf.Value);
    }

    /// <summary>Druckmodell, Vorlage und Drucklayout; was am Layout fehlt, wird ein Hinweis.</summary>
    private async Task<Result<PrintInput>> PrepareAsync(OfferId id, Guid templateId, CancellationToken ct)
    {
        var source = await loader.LoadAsync(id, ct);
        if (source.IsFailed)
        {
            return Result.Fail<PrintInput>(source.Errors);
        }

        var model = source.Value.Model;
        var content = await templates.GetContentAsync(templateId, model.Language, ct);
        if (content.IsFailed)
        {
            return Result.Fail<PrintInput>(content.Errors);
        }

        if (!_usages.Contains(content.Value.Usage, StringComparer.Ordinal))
        {
            return Result.Fail<PrintInput>(OfferPrintErrors.TemplateNotForOffers(content.Value.Name));
        }

        var warnings = new List<string>(source.Value.Warnings);
        var departmentId = source.Value.DepartmentId == Guid.Empty ? (Guid?)null : source.Value.DepartmentId;
        var effective = await layouts.GetEffectiveAsync(content.Value.Id, departmentId, ct);
        OfferPrintLayout? layout = null;
        if (effective.IsFailed)
        {
            warnings.Add("Das Drucklayout konnte nicht gelesen werden; das PDF erscheint ohne Briefkopf: " + Message(effective));
        }
        else if (!layouts.IsAvailable || effective.Value is null)
        {
            warnings.Add("Die Drucklayouts (Modul Dokumente) sind noch nicht angeschlossen; das PDF erscheint ohne Briefkopf.");
        }
        else
        {
            layout = effective.Value;
            if (layout.Source == OfferPrintLayoutSources.BuiltIn)
            {
                warnings.Add(
                    "Für diese Druckvorlage gibt es kein Drucklayout (weder an der Vorlage noch als Vorgabe des Bereichs oder der Firma); "
                    + "das PDF erscheint ohne Logo und Briefkopf.");
            }
        }

        var template = new OfferPrintTemplate(
            content.Value.Id,
            content.Value.Language,
            content.Value.Body,
            content.Value.Advertisement,
            content.Value.Footer,
            content.Value.Closing);
        return Result.Ok(new PrintInput(model, content.Value, template, layout, warnings));
    }

    /// <summary>
    /// Der Vertrag, der den Abschnitt enthält: über die Id des Vertrags, sonst (Vorlage nennt nur
    /// den Abschnitt) unter allen Verträgen des Mandanten.
    /// </summary>
    private async Task<Contract?> FindContractAsync(Guid? contractId, Guid blockId, CancellationToken ct)
    {
        if (contractId is { } value && value != Guid.Empty)
        {
            return await contracts.GetByIdAsync(ContractId.From(value), ct);
        }

        var all = await contracts.ListAsync(ct);
        return all.FirstOrDefault(contract => contract.ActiveBlocks.Any(block => block.Id.Value == blockId));
    }

    private async Task<Result<OfferPdf>> RenderAsync(
        OfferPrintComposition composition,
        string fileName,
        IReadOnlyList<string> warnings,
        CancellationToken ct)
    {
        RenderedPdf pdf;
        try
        {
            pdf = await renderer.RenderAsync(composition.Document, ct);
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<OfferPdf>(OfferPrintErrors.NotPrintable(exception.Message));
        }

        return Result.Ok(new OfferPdf(
            pdf.Content,
            fileName,
            pdf.PageCount,
            composition.Unresolved,
            [.. warnings, .. composition.Warnings]));
    }

    private static string Message(IResultBase result) =>
        result.Errors.Count > 0 ? result.Errors[0].Message : "unbekannter Fehler";

    private sealed record PrintInput(
        OfferPrintModel Model,
        OfferTemplateContent Content,
        OfferPrintTemplate Template,
        OfferPrintLayout? Layout,
        IReadOnlyList<string> Warnings);
}

/// <summary>Fehler des Offertdrucks.</summary>
public static class OfferPrintErrors
{
    /// <summary>Regelname: Die Vorlage gehört zu einem anderen Dokument.</summary>
    public const string TemplateUsageRule = "quotation.offer_print.template_usage";

    /// <summary>Regelname: Das Dokument lässt sich nicht darstellen.</summary>
    public const string NotPrintableRule = "quotation.offer_print.not_printable";

    /// <summary>Regelname: Die Druckvorlage nennt keinen Vertrag.</summary>
    public const string NoContractRule = "quotation.offer_print.no_contract";

    /// <summary>Regelname: Der Vertrag der Druckvorlage ist gelöscht oder hat keinen Text.</summary>
    public const string ContractUnavailableRule = "quotation.offer_print.contract_unavailable";

    public static BusinessRuleError TemplateNotForOffers(string templateName)
    {
        var error = new BusinessRuleError($"Die Druckvorlage «{templateName}» ist nicht für Offerten bestimmt.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, TemplateUsageRule);
        return error;
    }

    public static BusinessRuleError NotPrintable(string message)
    {
        var error = new BusinessRuleError($"Das PDF lässt sich nicht erstellen: {message}");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, NotPrintableRule);
        return error;
    }

    public static BusinessRuleError NoContract()
    {
        var error = new BusinessRuleError("Die Druckvorlage nennt keinen Vertrag.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, NoContractRule);
        return error;
    }

    public static BusinessRuleError ContractMissing(string templateName)
    {
        var error = new BusinessRuleError(
            $"Der Vertrag der Druckvorlage «{templateName}» ist gelöscht; bitte in der Maske «Druckvorlage» einen anderen wählen.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, ContractUnavailableRule);
        return error;
    }

    public static BusinessRuleError ContractEmpty(string contractName)
    {
        var error = new BusinessRuleError($"Der Vertrag «{contractName}» hat keinen Text.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, ContractUnavailableRule);
        return error;
    }

    public static NotFoundError OfferNotFound(Guid id) => new("Offerte", id);
}
