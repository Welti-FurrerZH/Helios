namespace Helios.Modules.Warehouse.Application.CustomerStorage.Common;

/// <summary>Ein Druck des Kundenlagers als PDF (wie <c>DispositionListPdf</c>).</summary>
/// <param name="Content">Inhalt.</param>
/// <param name="FileName">Dateiname.</param>
/// <param name="PageCount">Seiten.</param>
public sealed record CustomerStoragePdf(byte[] Content, string FileName, int PageCount);

/// <summary>Gut mit erwarteter Versionsmarke (Teilauslagerung, Löschen, Transfer).</summary>
/// <param name="GoodId">Gut.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Laden.</param>
public sealed record GoodVersion(Guid GoodId, uint ExpectedVersion);
