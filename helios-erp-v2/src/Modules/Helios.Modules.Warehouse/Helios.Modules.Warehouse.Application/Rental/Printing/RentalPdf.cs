namespace Helios.Modules.Warehouse.Application.Rental.Printing;

/// <summary>Das PDF des Mietkontos (R-70 bis R-73).</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="FileName">Vorgeschlagener Dateiname, z. B. «Mietkonto-10234.pdf».</param>
/// <param name="PageCount">Anzahl Seiten.</param>
public sealed record RentalPdf(byte[] Content, string FileName, int PageCount)
{
    /// <summary>Nur Grösse und Seitenzahl: Der Inhalt gehört in kein Protokoll.</summary>
    public override string ToString() => $"{nameof(RentalPdf)} {{ Bytes = {Content?.Length ?? 0}, Seiten = {PageCount} }}";
}
