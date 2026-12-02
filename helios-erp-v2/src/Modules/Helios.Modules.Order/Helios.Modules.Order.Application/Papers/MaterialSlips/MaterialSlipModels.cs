using Helios.Modules.Order.Domain.Papers;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Papers.MaterialSlips;

/// <summary>Ein Artikel des leeren Materialscheins (MS-11; Katalog über den Port des Pakets PL).</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Name">Bezeichnung in der Sprache des Scheins.</param>
/// <param name="Kind">Art des Artikels; nur Verkauf und Miete stehen auf dem Schein.</param>
public sealed record MaterialSlipCatalogItem(Guid ItemId, string Number, string Name, PriceLineKind Kind);

/// <summary>Eine Zeile des Materials.</summary>
/// <param name="PositionId">Die Position; leer für eine Zeile des leeren Scheins.</param>
/// <param name="ItemText">Text der Zeile (MS-04).</param>
/// <param name="Quantity">Gedruckte Menge (MS-02); <c>null</c> oder 0 = leer gedruckt.</param>
public sealed record MaterialSlipLine(Guid? PositionId, string ItemText, decimal? Quantity);

/// <summary>Eine gedruckte Zeile der zweispaltigen Tabelle (MS-05).</summary>
/// <param name="Left">Zeile der linken Hälfte.</param>
/// <param name="Right">Zeile der rechten Hälfte; <c>null</c>, wenn die rechte Hälfte kürzer ist.</param>
public sealed record MaterialSlipRow(MaterialSlipLine? Left, MaterialSlipLine? Right);

/// <summary>
/// Andockstelle Paket X6: Unterschriften der Rückdatei (Bilder PNG/JPEG) und Namen der Unterzeichner
/// (Entwurf Materialschein 6.3; <c>usp_ORDE_LL_InitOrderTaskDeliveryNotePDF.sql</c>). Mit Unterschriften
/// druckt der Schein sie untereinander statt der leeren Felder.
/// </summary>
/// <param name="SenderImage">Unterschrift des Absenders; <c>null</c> = freier Platz.</param>
/// <param name="SenderName">Name des Absenders.</param>
/// <param name="RecipientImage">Unterschrift des Empfängers; <c>null</c> = freier Platz.</param>
/// <param name="RecipientName">Name des Empfängers.</param>
public sealed record MaterialSlipSignatures(PrintImage? SenderImage, string SenderName, PrintImage? RecipientImage, string RecipientName);

/// <summary>Zuordnung der Auftragspapiere zu den Varianten des Materialscheins.</summary>
public static class MaterialSlipVariants
{
    /// <summary>Rüstschein → <see cref="MaterialSlipVariant.Picking"/>, Lieferschein → <see cref="MaterialSlipVariant.Delivery"/>, sonst <c>null</c>.</summary>
    public static MaterialSlipVariant? From(OrderPaperKind kind) => kind switch
    {
        OrderPaperKind.PickingSlip => MaterialSlipVariant.Picking,
        OrderPaperKind.DeliveryNote => MaterialSlipVariant.Delivery,
        _ => null,
    };
}
