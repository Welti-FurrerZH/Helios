using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.CalculationTemplates;

/// <summary>
/// Zeile eines Kalkulationsschemas (Altsystem: <c>tblCalculationDetail</c>): eine Kostenart, die
/// beim Kalkulieren einer Offerte als Zeile des Verkehrsträgers angelegt wird.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="IsIncluded"/> heisst im Altsystem <c>IsOption</c> und ist in der Maske des Schemas
/// mit «Optionen» beschriftet. In der Offerte heisst dieselbe Spalte «inkludiert», und nur
/// Zeilen mit dem Wert 1 zählen zum Total (<c>xsCalculationManager.ReCalcTotals</c>). Das Feld
/// trägt hier den Namen seiner Wirkung.
/// </para>
/// <para>
/// Gelöschte Zeilen bleiben als Historie in der Tabelle (Altsystem: <c>dbStatus = 'D'</c>),
/// werden aber nicht mehr geladen.
/// </para>
/// </remarks>
public sealed class CalculationTemplateLine : Entity<CalculationTemplateLineId>, IAuditable, IAuditStamp
{
    public const int DescriptionMaxLength = 255;

    /// <summary>Länge des Kennzeichens «Calc» (Altsystem <c>strCalc nvarchar(50)</c>).</summary>
    public const int CalcCodeMaxLength = 50;

    /// <summary>
    /// Grösste zulässige Sortierung. Die Offerte legt die Zeilen «Profit» und «Total» auf die
    /// Plätze 998 und 999 (<see cref="QuotationCalculationPlan"/>); eine Zeile des Schemas muss
    /// davor liegen.
    /// </summary>
    public const int SortOrderMax = QuotationCalculationPlan.ProfitSortOrder - 1;

    /// <summary>Nachkommastellen der Preise (Altsystem <c>decimal(18,4)</c>).</summary>
    public const int PriceDecimals = 4;

    /// <summary>Grösster Betrag eines Preises, positiv wie negativ (<c>decimal(18,4)</c>).</summary>
    public const decimal PriceMax = 99_999_999_999_999.9999m;

    internal CalculationTemplateLine(CalculationTemplateLineId id, CalculationTemplateLineData data, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Change(data);
    }

    private CalculationTemplateLine()
    {
    }

    /// <summary>Reihenfolge innerhalb des Schemas (Altsystem <c>intSort</c>).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Bezeichnung der Kostenzeile (Altsystem <c>strDescription</c>).</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>
    /// «Dienstleistung»: Die Offerte füllt den Betrag der Zeile mit der Summe ihrer Positionen
    /// der Gruppe Dienstleistung aus den gewählten Etappen.
    /// </summary>
    public bool IsServiceItem { get; private set; }

    /// <summary>
    /// «Verkauf»: Die Offerte füllt den Betrag der Zeile mit der Summe ihrer Positionen der
    /// Gruppe Verkauf aus den gewählten Etappen. Ist auch <see cref="IsServiceItem"/> gesetzt,
    /// gilt «Verkauf» (so das Altsystem).
    /// </summary>
    public bool IsSalesItem { get; private set; }

    /// <summary>Die Zeile zählt zum Total der Kalkulation (Altsystem <c>IsOption</c>).</summary>
    public bool IsIncluded { get; private set; }

    /// <summary>Kostenpreis in Firmenwährung (Altsystem <c>decPrice</c>).</summary>
    public decimal Price { get; private set; }

    /// <summary>Verkaufspreis in Firmenwährung (Altsystem <c>decPriceSell</c>).</summary>
    public decimal SalesPrice { get; private set; }

    /// <summary>
    /// Kennzeichen «Calc» (Altsystem <c>strCalc</c>). Ist es nicht leer, sperrt die Offerte die
    /// Preise der Zeile, und der Druck zeigt die Menge.
    /// </summary>
    public string CalcCode { get; private set; } = string.Empty;

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCalculationDetail.intCalculationDID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>Die Angaben der Zeile als Wert, z. B. um ein Schema zu kopieren.</summary>
    public CalculationTemplateLineData ToData() =>
        new(SortOrder, Description, IsServiceItem, IsSalesItem, IsIncluded, Price, SalesPrice, CalcCode);

    internal void Change(CalculationTemplateLineData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Zeile unberührt.
        if (data.SortOrder is < 0 or > SortOrderMax)
        {
            throw new BusinessRuleViolationException(
                "quotation.calculation_template.line_sort_order_out_of_range",
                $"Die Sortierung der Zeile muss eine ganze Zahl von 0 bis {SortOrderMax} sein.");
        }

        var description = CalculationTemplate.Limit(
            data.Description,
            DescriptionMaxLength,
            "quotation.calculation_template.line_description_too_long",
            "Die Bezeichnung der Zeile");
        var calcCode = CalculationTemplate.Limit(
            data.CalcCode,
            CalcCodeMaxLength,
            "quotation.calculation_template.line_calc_code_too_long",
            "Das Kennzeichen «Calc»");
        var price = CheckPrice(data.Price, "quotation.calculation_template.line_price_invalid", "Der Preis");
        var salesPrice = CheckPrice(data.SalesPrice, "quotation.calculation_template.line_sales_price_invalid", "Der Preis VK");

        SortOrder = data.SortOrder;
        Description = description;
        IsServiceItem = data.IsServiceItem;
        IsSalesItem = data.IsSalesItem;
        IsIncluded = data.IsIncluded;
        Price = price;
        SalesPrice = salesPrice;
        CalcCode = calcCode;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    /// <summary>Ein Preis hat höchstens vier Nachkommastellen und passt in <c>decimal(18,4)</c>.</summary>
    public static bool IsValidPrice(decimal value) =>
        Math.Abs(value) <= PriceMax && decimal.Round(value, PriceDecimals) == value;

    private static decimal CheckPrice(decimal value, string rule, string fieldName)
    {
        if (!IsValidPrice(value))
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {PriceDecimals} Nachkommastellen haben und im Betrag nicht grösser als {PriceMax} sein.");
        }

        return value;
    }
}
