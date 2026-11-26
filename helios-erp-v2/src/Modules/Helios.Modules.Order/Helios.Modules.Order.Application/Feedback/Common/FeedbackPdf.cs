namespace Helios.Modules.Order.Application.Feedback.Common;

/// <summary>Ein erzeugtes PDF der Rückmeldung, z. B. «Amortisation Packmaterial» (Entwurf Rückmeldung 5.5).</summary>
/// <param name="Content">Das PDF.</param>
/// <param name="FileName">Vorgeschlagener Dateiname mit Endung.</param>
/// <param name="PageCount">Anzahl Seiten.</param>
public sealed record FeedbackPdf(byte[] Content, string FileName, int PageCount);
