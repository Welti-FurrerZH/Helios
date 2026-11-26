using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>
/// Kette nach <c>docs/druck/druckgrundlage.md</c>: Druckmodell + Druckvorlage (wahlweise) +
/// Drucklayout + Zahlteil → <see cref="InvoicePrintComposer"/> → <see cref="PrintDocument"/> →
/// <see cref="IPdfRenderer"/>. Ohne Vorlage gilt das Drucklayout des Bereichs (Entwurf 5.7).
/// </summary>
/// <remarks>
/// Die Titelzeile nennt wie die Muster-Rechnung «Seite 1/n». Wie viele Seiten es sind, weiss erst
/// das PDF: Weicht die Schätzung des Zusammenstellens ab, wird mit der richtigen Zahl ein zweites
/// Mal dargestellt (die Zeile ist mit jeder Zahl gleich hoch, der Umbruch bleibt gleich). Im
/// Sammeldruck werden dazu die Seiten jeder Rechnung so gezählt, wie sie im Sammeldruck steht.
/// </remarks>
public sealed class InvoicePdfBuilder(
    IInvoicePrintModelLoader loader,
    IInvoiceTemplateSource templates,
    IInvoicePrintLayoutSource layouts,
    IInvoicePaymentSlipSource paymentSlips,
    IPdfRenderer renderer) : IInvoicePdfBuilder
{
    /// <summary>Verwendung «Rechnung» einer Druckvorlage.</summary>
    public const string InvoiceUsage = "invoice";

    /// <summary>Verwendung «alle Dokumente» einer Druckvorlage.</summary>
    public const string GeneralUsage = "general";

    /// <summary>Verwendungen, deren Vorlagen eine Rechnung drucken darf (Entwurf 5.7).</summary>
    public static IReadOnlyList<string> TemplateUsages { get; } = [InvoiceUsage, GeneralUsage];

    /// <summary>Dateiname des Sammeldrucks.</summary>
    public const string BatchFileName = "Rechnungen.pdf";

    /// <summary>Vorsatz der Gründe, weshalb kein Zahlteil gedruckt wird.</summary>
    public const string PaymentSlipFindingPrefix = "QR-Zahlteil: ";

    /// <inheritdoc />
    public async Task<Result<InvoicePdf>> BuildAsync(Guid id, Guid? templateId, bool asCopy, CancellationToken ct)
    {
        var source = await loader.LoadAsync(id, asCopy, ct);
        if (source.IsFailed)
        {
            return Result.Fail<InvoicePdf>(source.Errors);
        }

        var model = source.Value.Model;
        var warnings = new List<string>(source.Value.Warnings);

        var texts = InvoicePrintTexts.None;
        var chosen = templateId is { } value && value != Guid.Empty ? value : (Guid?)null;
        if (chosen is { } wanted)
        {
            var content = await templates.GetContentAsync(wanted, model.Language, ct);
            if (content.IsFailed)
            {
                return Result.Fail<InvoicePdf>(content.Errors);
            }

            if (!TemplateUsages.Contains(content.Value.Usage, StringComparer.Ordinal))
            {
                return Result.Fail<InvoicePdf>(InvoicePrintErrors.TemplateNotForInvoices(content.Value.Name));
            }

            texts = new InvoicePrintTexts(content.Value.Advertisement, content.Value.Footer, content.Value.Closing);
        }

        var layout = await LayoutAsync(chosen, source.Value.DepartmentId, warnings, ct);
        var part = Prepare(model, texts, layout, warnings);
        var composition = part.Compose(null);
        try
        {
            var pdf = await renderer.RenderAsync(composition.Document, ct);
            if (pdf.PageCount > 0 && pdf.PageCount != composition.StatedPageCount)
            {
                composition = part.Compose(pdf.PageCount);
                pdf = await renderer.RenderAsync(composition.Document, ct);
            }

            // zahlteil/B5: Ohne lesbares Drucklayout ist das PDF kein vollständiger Beleg (die Ablage lehnt es ab).
            return Result.Ok(Finish(pdf, composition, InvoicePrintComposer.FileName(model), warnings) with { IsWithoutLayout = layout is null });
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<InvoicePdf>(InvoicePrintErrors.NotPrintable(exception.Message));
        }
    }

    /// <inheritdoc />
    public async Task<Result<InvoicePdf>> BuildManyAsync(IReadOnlyList<Guid> ids, bool asCopy, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Fail<InvoicePdf>(InvoicePrintErrors.InvoiceNotFound(Guid.Empty));
        }

        if (wanted.Count > InvoicePrintLimits.MaxBatch)
        {
            return Result.Fail<InvoicePdf>(InvoicePrintErrors.BatchTooLarge(wanted.Count));
        }

        var sources = await loader.LoadManyAsync(wanted, asCopy, ct);
        if (sources.IsFailed)
        {
            return Result.Fail<InvoicePdf>(sources.Errors);
        }

        var warnings = new List<string>();
        var layoutsByDepartment = new Dictionary<Guid, InvoicePrintLayout?>();
        InvoicePrintLayout? layoutWithoutDepartment = null;
        var layoutWithoutDepartmentRead = false;
        var prepared = new List<PreparedPart>(sources.Value.Count);
        foreach (var source in sources.Value)
        {
            AddDistinct(warnings, source.Warnings);

            InvoicePrintLayout? layout;
            if (source.DepartmentId is { } departmentId)
            {
                if (!layoutsByDepartment.TryGetValue(departmentId, out layout))
                {
                    layout = await LayoutAsync(null, departmentId, warnings, ct);
                    layoutsByDepartment[departmentId] = layout;
                }
            }
            else
            {
                if (!layoutWithoutDepartmentRead)
                {
                    layoutWithoutDepartment = await LayoutAsync(null, null, warnings, ct);
                    layoutWithoutDepartmentRead = true;
                }

                layout = layoutWithoutDepartment;
            }

            prepared.Add(Prepare(source.Model, InvoicePrintTexts.None, layout, warnings));
        }

        var withoutLayout = prepared.Exists(part => part.Layout is null);
        try
        {
            if (prepared.Count == 1)
            {
                var single = prepared[0].Compose(null);
                var pdf = await renderer.RenderAsync(single.Document, ct);
                if (pdf.PageCount > 0 && pdf.PageCount != single.StatedPageCount)
                {
                    single = prepared[0].Compose(pdf.PageCount);
                    pdf = await renderer.RenderAsync(single.Document, ct);
                }

                return Result.Ok(Finish(pdf, single, InvoicePrintComposer.FileName(sources.Value[0].Model), warnings) with { IsWithoutLayout = withoutLayout });
            }

            // Jede Rechnung zählt ihre Seiten so, wie sie im Sammeldruck steht; dann der Sammeldruck.
            var parts = prepared.Select(part => part.Compose(null)).ToList();
            for (var index = 0; index < parts.Count; index++)
            {
                var counted = await renderer.RenderAsync(InvoicePrintComposer.BatchPartDocument(parts, index), ct);
                if (counted.PageCount > 0 && counted.PageCount != parts[index].StatedPageCount)
                {
                    parts[index] = prepared[index].Compose(counted.PageCount);
                }
            }

            var combined = InvoicePrintComposer.Combine(parts, $"Rechnungen ({parts.Count})");
            var all = await renderer.RenderAsync(combined.Document, ct);
            return Result.Ok(Finish(all, combined, BatchFileName, warnings) with { IsWithoutLayout = withoutLayout });
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<InvoicePdf>(InvoicePrintErrors.NotPrintable(exception.Message));
        }
    }

    /// <summary>
    /// Alles, was die Rechnung zum Zusammenstellen braucht, einmal gelesen; der Zahlteil wird einmal
    /// gebildet. Gründe ohne Zahlteil kommen in die Hinweise.
    /// </summary>
    private PreparedPart Prepare(InvoicePrintModel model, InvoicePrintTexts texts, InvoicePrintLayout? layout, List<string> warnings)
    {
        PrintBlock? slip = null;
        if (model.PaymentSlip is { } data && !model.IsDraft && !model.IsCreditNote)
        {
            var created = paymentSlips.Create(data);
            slip = created.Block;
            if (slip is null)
            {
                AddDistinct(warnings, created.Findings.Select(finding => PaymentSlipFindingPrefix + finding));
            }
        }

        return new PreparedPart(model, texts, layout, slip);
    }

    /// <summary>Das wirksame Drucklayout; was daran fehlt, wird ein Hinweis und der Druck erscheint ohne Briefkopf.</summary>
    private async Task<InvoicePrintLayout?> LayoutAsync(Guid? templateId, Guid? departmentId, List<string> warnings, CancellationToken ct)
    {
        var effective = await layouts.GetEffectiveAsync(templateId, departmentId, ct);
        if (effective.IsFailed)
        {
            AddDistinct(warnings, ["Das Drucklayout konnte nicht gelesen werden; das PDF erscheint ohne Briefkopf: " + Message(effective)]);
            return null;
        }

        if (!layouts.IsAvailable || effective.Value is null)
        {
            AddDistinct(warnings, ["Die Drucklayouts (Modul Dokumente) sind noch nicht angeschlossen; das PDF erscheint ohne Briefkopf."]);
            return null;
        }

        if (effective.Value.Source == "builtIn")
        {
            AddDistinct(
                warnings,
                ["Für diese Rechnung gibt es kein Drucklayout (weder an der Vorlage noch als Vorgabe des Bereichs oder der Firma); das PDF erscheint ohne Logo und Briefkopf."]);
        }

        return effective.Value;
    }

    private static InvoicePdf Finish(RenderedPdf pdf, InvoicePrintComposition composition, string fileName, List<string> warnings)
    {
        AddDistinct(warnings, composition.Warnings);
        if (composition.Unresolved.Count > 0)
        {
            AddDistinct(warnings, ["Nicht ersetzte Marken (sie fehlen im PDF): " + InvoicePlaceholders.Tokens(composition.Unresolved)]);
        }

        return new InvoicePdf(pdf.Content, fileName, pdf.PageCount, warnings);
    }

    private static void AddDistinct(List<string> target, IEnumerable<string> items)
    {
        foreach (var item in items)
        {
            if (!target.Contains(item, StringComparer.Ordinal))
            {
                target.Add(item);
            }
        }
    }

    private static string Message(IResultBase result) =>
        result.Errors.Count > 0 ? result.Errors[0].Message : "unbekannter Fehler";

    /// <summary>Eine Rechnung, bereit zum Zusammenstellen mit einer beliebigen Seitenzahl in der Titelzeile.</summary>
    private sealed record PreparedPart(InvoicePrintModel Model, InvoicePrintTexts Texts, InvoicePrintLayout? Layout, PrintBlock? Slip)
    {
        public InvoicePrintComposition Compose(int? pageCount) =>
            InvoicePrintComposer.Compose(Model, Texts, Layout?.Page, Layout?.Letterhead, Slip, pageCount);
    }
}

/// <summary>
/// Liefert das PDF für Druck und Mail und führt die Ablage der definitiven Rechnung (Entwurf 5.8).
/// </summary>
public sealed class InvoicePdfArchive(
    IInvoiceRepository invoices,
    IInvoicePdfBuilder builder,
    IInvoiceDocumentArchive archive) : IInvoicePdfArchive
{
    /// <summary>Hinweis, wenn zu einem abgelegten Beleg eine Druckvorlage gewählt wurde.</summary>
    public const string ArchivedTemplateWarning =
        "Geliefert wird der beim Abschliessen abgelegte Beleg; die gewählte Druckvorlage gilt nur für eine Kopie.";

    /// <summary>
    /// Hinweis, wenn zu einer definitiven Rechnung ohne abgelegten Beleg eine Druckvorlage gewählt wurde: Der
    /// Beleg entsteht wie beim Abschliessen ohne Vorlage (Nachprüfung zahlteil/B5).
    /// </summary>
    public const string RecordTemplateWarning =
        "Geliefert wird der Beleg der Rechnung, erzeugt ohne Druckvorlage; die gewählte Druckvorlage gilt nur für eine Kopie.";

    /// <summary>Hinweis, wenn die Ablage nicht angeschlossen ist.</summary>
    public const string ArchiveUnavailableWarning =
        "Die Dokumentablage ist noch nicht angeschlossen; das PDF wurde neu erzeugt und nicht abgelegt.";

    /// <summary>
    /// Hinweis, wenn das PDF ohne lesbares Drucklayout entstand (zahlteil/B5): Es wird nicht als Beleg
    /// abgelegt, damit kein Beleg dauerhaft ohne Briefkopf bleibt; der nächste Druck oder die nächste Mail
    /// holt die Ablage nach.
    /// </summary>
    public const string NotArchivedWithoutLayoutWarning =
        "Das PDF wurde ohne Briefkopf erzeugt und deshalb nicht als Beleg abgelegt; die Ablage wird beim nächsten Druck nachgeholt, sobald das Drucklayout lesbar ist.";

    /// <inheritdoc />
    public async Task<Result<InvoicePdf>> GetAsync(Guid id, Guid? templateId, bool asCopy, CancellationToken ct)
    {
        var invoice = await invoices.GetByIdAsync(InvoiceDocumentId.From(id), ct);
        if (invoice is null)
        {
            return Result.Fail<InvoicePdf>(InvoicePrintErrors.InvoiceNotFound(id));
        }

        if (asCopy || !IsRecord(invoice))
        {
            return await builder.BuildAsync(id, templateId, asCopy, ct);
        }

        var stored = await archive.FindAsync(id, ct);
        if (stored is not null)
        {
            IReadOnlyList<string> notes = templateId is { } chosen && chosen != Guid.Empty ? [ArchivedTemplateWarning] : [];
            return Result.Ok(new InvoicePdf(stored.Content, stored.FileName, 0, notes));
        }

        // Berichtigt (Nachprüfung zahlteil/B5): Der Beleg entsteht wie beim Abschliessen ohne Druckvorlage
        // (EnsureArchivedAsync). Vorher legte das Nachholen mit einer gewählten Vorlage deren Texte im Beleg ab,
        // und alle späteren Drucke und Mails lieferten diese. Die Vorlage gilt nur für eine Kopie.
        var built = await builder.BuildAsync(id, null, false, ct);
        if (built.IsFailed)
        {
            return built;
        }

        // zahlteil/B5: Ohne lesbares Drucklayout wird geliefert, aber nicht abgelegt.
        var note = built.Value.IsWithoutLayout ? NotArchivedWithoutLayoutWarning : await StoreAsync(id, built.Value, ct);
        var withTemplate = templateId is { } wanted && wanted != Guid.Empty;
        if (note is null && !withTemplate)
        {
            return built;
        }

        List<string> warnings = [.. built.Value.Warnings];
        if (note is not null)
        {
            warnings.Add(note);
        }

        if (withTemplate)
        {
            warnings.Add(RecordTemplateWarning);
        }

        return Result.Ok(built.Value with { Warnings = warnings });
    }

    /// <inheritdoc />
    public async Task<Result<InvoicePdf>> EnsureArchivedAsync(Guid id, CancellationToken ct)
    {
        var invoice = await invoices.GetByIdAsync(InvoiceDocumentId.From(id), ct);
        if (invoice is null)
        {
            return Result.Fail<InvoicePdf>(InvoicePrintErrors.InvoiceNotFound(id));
        }

        if (!IsRecord(invoice))
        {
            return Result.Fail<InvoicePdf>(InvoicePrintErrors.NotFinal());
        }

        // Ohne Ablage gibt es nichts abzulegen: kein PDF auf Vorrat (es entsteht bei jedem Druck neu).
        if (!archive.IsAvailable)
        {
            return Result.Fail<InvoicePdf>(IntegrationErrors.Unavailable("invoice_document_archive"));
        }

        var stored = await archive.FindAsync(id, ct);
        if (stored is not null)
        {
            return Result.Ok(new InvoicePdf(stored.Content, stored.FileName, 0, []));
        }

        var built = await builder.BuildAsync(id, null, false, ct);
        if (built.IsFailed)
        {
            return built;
        }

        // zahlteil/B5: Ein PDF ohne lesbares Drucklayout wird kein dauerhafter Beleg; der Hinweis geht an das
        // Abschliessen, die Ablage holt der nächste Druck oder die nächste Mail nach (GetAsync).
        if (built.Value.IsWithoutLayout)
        {
            return Result.Ok(built.Value with { Warnings = [.. built.Value.Warnings, NotArchivedWithoutLayoutWarning] });
        }

        var saved = await archive.StoreAsync(id, built.Value.FileName, built.Value.Content, ct);
        return saved.IsFailed ? Result.Fail<InvoicePdf>(saved.Errors) : built;
    }

    /// <summary>Ein Beleg ist nur die im neuen System abgeschlossene Rechnung; eine übernommene wird nie abgelegt.</summary>
    private static bool IsRecord(InvoiceDocument invoice) =>
        invoice.IsFinal && !invoice.IsLegacy && invoice.DebtorSnapshot is not null && invoice.PaymentSnapshot is not null;

    /// <summary>Legt ab; liefert einen Hinweis, wenn das nicht ging.</summary>
    private async Task<string?> StoreAsync(Guid id, InvoicePdf pdf, CancellationToken ct)
    {
        if (!archive.IsAvailable)
        {
            return ArchiveUnavailableWarning;
        }

        var saved = await archive.StoreAsync(id, pdf.FileName, pdf.Content, ct);
        return saved.IsFailed
            ? "Das PDF konnte nicht abgelegt werden: " + (saved.Errors.Count > 0 ? saved.Errors[0].Message : "unbekannter Fehler")
            : null;
    }
}
