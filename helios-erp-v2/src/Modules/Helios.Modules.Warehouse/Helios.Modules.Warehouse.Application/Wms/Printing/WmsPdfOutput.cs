using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

/// <summary>
/// Erzeugt das PDF eines Drucks: Ein Dokument trägt höchstens 2'000 Bausteine (Grenze des Drucks), darum werden viele
/// Etiketten in Teilen gesetzt und zu einem PDF zusammengefügt. Was der Druck ablehnt (Grenzen, Bild, Grösse), kommt
/// als Regel <see cref="WmsPrintRuleNames.NotPrintable"/> mit der Meldung des Drucks zurück.
/// </summary>
internal static class WmsPdfOutput
{
    /// <summary>
    /// Bausteine je Dokument, die der Druck annimmt (<c>Helios.Shared.Printing.PrintDocumentChecker.MaxBlocks</c>; dort
    /// intern). Jede Teilgrösse wird aus den Bausteinen je Eintrag abgeleitet (<see cref="PerDocument"/>).
    /// </summary>
    public const int MaxBlocksPerDocument = 2000;

    /// <summary>Seriennummer-Etiketten je Teildokument: 300 × 6 Bausteine = höchstens 1'800 (Reserve zu 2'000).</summary>
    public const int SerialLabelsPerDocument = 300;

    /// <summary>Lagerplatz-Etiketten je Teildokument: 450 × 4 Bausteine = höchstens 1'800.</summary>
    public const int BinLabelsPerDocument = 450;

    /// <summary>Infoblätter je Teildokument (Bilder bis 10 MB); mehr nur, damit die Teile die Höchstzahl Dateien einhalten.</summary>
    public const int SheetsPerDocument = 25;

    /// <summary>
    /// Bilder des Infoblatts zusammen je Druck: 30 MB. Das zusammengefügte PDF darf höchstens 50 MB gross sein
    /// (<see cref="PdfMergeLimits.MaxTotalBytes"/>); der Rest bleibt für Text, Schriften und QR-Codes. Weitere Bilder
    /// entfallen mit Hinweis, statt dass der Druck erst beim Zusammenfügen scheitert.
    /// </summary>
    public const long PictureBudgetBytes = 30L * 1024 * 1024;

    /// <summary>Höchstens so viele Hinweise je Druck; der Rest wird gezählt.</summary>
    public const int MaxWarnings = 20;

    /// <summary>
    /// Einträge je Teildokument: die gewünschte Grösse, mehr nur, wenn sonst mehr als <see cref="PdfMergeLimits.MaxFiles"/>
    /// Teile entstünden; nie mehr, als <see cref="MaxBlocksPerDocument"/> bei <paramref name="blocksPerEntry"/> zulässt.
    /// </summary>
    public static int PerDocument(int count, int preferred, int blocksPerEntry)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(blocksPerEntry, 1);
        var byBlocks = Math.Max(1, MaxBlocksPerDocument / blocksPerEntry);
        var byFiles = (Math.Max(count, 0) + PdfMergeLimits.MaxFiles - 1) / PdfMergeLimits.MaxFiles;
        return Math.Clamp(Math.Max(preferred, byFiles), 1, byBlocks);
    }

    /// <summary>Setzt ein Dokument.</summary>
    public static async Task<Result<RenderedPdf>> RenderAsync(IPdfRenderer renderer, PrintDocument document, CancellationToken cancellationToken)
    {
        try
        {
            return Result.Ok(await renderer.RenderAsync(document, cancellationToken).ConfigureAwait(false));
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<RenderedPdf>(NotPrintable(exception.Message));
        }
    }

    /// <summary>Fügt die Teile zusammen; ein einzelner Teil bleibt, wie er ist.</summary>
    public static async Task<Result<RenderedPdf>> MergeAsync(IPdfMerger merger, IReadOnlyList<RenderedPdf> parts, string title, CancellationToken cancellationToken)
    {
        if (parts.Count == 1)
        {
            return Result.Ok(parts[0]);
        }

        try
        {
            return Result.Ok(await merger.MergeAsync([.. parts.Select(part => part.Content)], title, cancellationToken).ConfigureAwait(false));
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<RenderedPdf>(NotPrintable(exception.Message));
        }
    }

    /// <summary>Setzt die Einträge in Teilen zu <paramref name="perDocument"/> und fügt sie zusammen.</summary>
    public static async Task<Result<RenderedPdf>> RenderChunkedAsync<T>(
        IPdfRenderer renderer,
        IPdfMerger merger,
        IReadOnlyList<T> entries,
        int perDocument,
        Func<IReadOnlyList<T>, PrintDocument> build,
        string title,
        CancellationToken cancellationToken)
    {
        var parts = new List<RenderedPdf>();
        foreach (var chunk in entries.Chunk(perDocument))
        {
            var part = await RenderAsync(renderer, build(chunk), cancellationToken).ConfigureAwait(false);
            if (part.IsFailed)
            {
                return part;
            }

            parts.Add(part.Value);
        }

        return await MergeAsync(merger, parts, title, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Fehler «nicht druckbar».</summary>
    public static BusinessRuleError NotPrintable(string message) =>
        WarehouseErrors.Rule(WmsPrintRuleNames.NotPrintable, $"Das PDF lässt sich nicht erzeugen: {message}");

    /// <summary>Fehler «zu gross»: die Teile ergäben zusammen mehr als <see cref="PdfMergeLimits.MaxTotalBytes"/>.</summary>
    public static BusinessRuleError TooLarge() =>
        WarehouseErrors.Rule(
            WmsPrintRuleNames.TooLarge,
            $"Das PDF würde grösser als {PdfMergeLimits.MaxTotalBytes / (1024 * 1024)} MB. Bitte Auswahl einschränken.");

    /// <summary>Fehler «zu viele Etiketten» (WR-M65).</summary>
    public static BusinessRuleError TooManyLabels(int count, int maximum) =>
        WarehouseErrors.Rule(
            WmsPrintRuleNames.TooManyLabels,
            $"Die Auswahl ergäbe {count} Etiketten; höchstens {maximum} je Druck. Bitte Auswahl einschränken.");

    /// <summary>Hinweise begrenzt: die ersten <see cref="MaxWarnings"/>, dann «und n weitere».</summary>
    public static IReadOnlyList<string> Limit(IReadOnlyList<string> warnings)
    {
        if (warnings.Count <= MaxWarnings)
        {
            return warnings;
        }

        return [.. warnings.Take(MaxWarnings), $"… und {warnings.Count - MaxWarnings} weitere Hinweise."];
    }
}
