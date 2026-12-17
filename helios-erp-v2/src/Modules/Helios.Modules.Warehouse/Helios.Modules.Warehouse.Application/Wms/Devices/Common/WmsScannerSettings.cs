using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Common;

/// <summary>
/// Einstellungen der Scanner-App (Abschnitt <c>Helios:Warehouse:Wms:Scanner</c>; Entwurf «Scanner-App» 8.2). Die
/// Registrierung legt die Vorgaben an; der Host ersetzt sie durch die gelesenen Werte und setzt
/// <see cref="EnvironmentLabel"/> aus <c>Helios:Auth:EnvironmentLabel</c> (WR-S53).
/// </summary>
public sealed class WmsScannerSettings
{
    /// <summary>Abschnitt in <c>appsettings.json</c>.</summary>
    public const string SectionName = "Helios:Warehouse:Wms:Scanner";

    /// <summary>Höchstens so viele Zeilen je Liste (WR-S28; höchstens 2'000, die Grenze eines Buchungsvorgangs).</summary>
    public int MaxLinesPerDraft { get; set; } = DraftLimits.MaxLines;

    /// <summary>Grösste Menge eines Mengenartikels (WR-S22; höchstens 9'999).</summary>
    public int MaxQuantity { get; set; } = (int)DraftLimits.MaxQuantity;

    /// <summary>AIM-Kennungen der Scanner abtrennen und auswerten (WR-S11).</summary>
    public bool AcceptAimPrefix { get; set; } = true;

    /// <summary>Ab so vielen Tagen ohne Änderung meldet die Maske «Handscanner» eine offene Liste.</summary>
    public int OpenDraftNoticeDays { get; set; } = 3;

    /// <summary>Band der Umgebung (z. B. «Test»), leer in der Produktion (WR-S53).</summary>
    public string EnvironmentLabel { get; set; } = string.Empty;

    /// <summary>Wirksame Höchstzahl der Zeilen (1 bis 2'000).</summary>
    public int LineLimit => Math.Clamp(MaxLinesPerDraft, 1, DraftLimits.MaxLines);

    /// <summary>Wirksame grösste Menge (1 bis 9'999).</summary>
    public decimal QuantityLimit => Math.Clamp(MaxQuantity, (int)DraftLimits.MinQuantity, (int)DraftLimits.MaxQuantity);
}
