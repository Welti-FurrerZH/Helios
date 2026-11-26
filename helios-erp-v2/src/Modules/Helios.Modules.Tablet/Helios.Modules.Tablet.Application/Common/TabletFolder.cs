using Helios.Modules.Tablet.Domain.Outbound;

namespace Helios.Modules.Tablet.Application.Common;

/// <summary>Die Ordner der Schnittstelle (Einstellungen 3.3).</summary>
public enum TabletFolderKind
{
    /// <summary>«Dispo2XOR» (<see cref="TabletOptions.OutboundFolder"/>); fremder Ordner, nur flache Namen.</summary>
    Outbound = 1,

    /// <summary>«XOR2Dispo» (<see cref="TabletOptions.InboundFolder"/>); fremder Ordner, nur flache Namen.</summary>
    Inbound = 2,

    /// <summary>Eigenes Archiv (<see cref="TabletOptions.ArchiveFolder"/>); Unterordner erlaubt.</summary>
    Archive = 3,

    /// <summary>Eigener Fehlerordner (<see cref="TabletOptions.ErrorFolder"/>); Unterordner erlaubt.</summary>
    Error = 4,

    /// <summary>Probeordner (<see cref="TabletOptions.DryRunFolder"/>); Unterordner erlaubt.</summary>
    DryRun = 5,

    /// <summary>Vergleich, Unterordner «Dispo2XOR» von <see cref="TabletOptions.CompareFolder"/> (7.3, V1 bis V3).</summary>
    CompareOutbound = 6,

    /// <summary>Vergleich, Unterordner «XOR2Dispo» von <see cref="TabletOptions.CompareFolder"/> (7.3, V4).</summary>
    CompareInbound = 7,
}

/// <summary>
/// Zugriff auf die Ordner der Schnittstelle (Entwurf 8.2). Die Umsetzung in der Infrastruktur prüft
/// jeden Namen (kein Schreiben ausserhalb der konfigurierten Ordner, keine Pfadteile aus
/// Dateiinhalten), verbindet sich vor jedem Zugriff mit dem Dienstkonto (Reg. C-072) und schreibt im
/// Probelauf nie in die fremden Ordner. In Tests: ein Ordner im Arbeitsspeicher.
/// </summary>
public interface ITabletFolder
{
    /// <summary>Dateien der obersten Ebene; ein fehlender eigener Ordner ergibt eine leere Liste, ein fehlender fremder (Outbound, Inbound) wirft <see cref="DirectoryNotFoundException"/>.</summary>
    Task<IReadOnlyList<TabletFolderEntry>> ListAsync(TabletFolderKind folder, CancellationToken cancellationToken);

    /// <summary>
    /// Schreibt unteilbar (XR-11): zuerst <c>&lt;Name&gt;.tmp</c> im Zielordner, dann Umbenennen. Eine
    /// bestehende Datei gleichen Namens wird nie überschrieben (<see cref="IOException"/>).
    /// </summary>
    Task WriteAtomicAsync(TabletFolderKind folder, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>
    /// Liest eine Datei, die sich seit 5 Sekunden nicht geändert hat und sich ausschliesslich öffnen
    /// lässt (XOR schreibt direkt in die Zieldatei); sonst und ohne Datei <c>null</c>.
    /// </summary>
    Task<byte[]?> TryReadStableAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken);

    /// <summary>Verschiebt eine Datei; der Zielname darf in eigenen Ordnern Unterordner enthalten («XOR2Dispo/2026/11/…»). Ein bestehendes Ziel wird nie überschrieben.</summary>
    Task MoveAsync(TabletFolderKind from, string fileName, TabletFolderKind to, string targetName, CancellationToken cancellationToken);

    /// <summary>Löscht eine Datei; eine fehlende Datei ist kein Fehler, ein fehlender fremder Ordner (Outbound, Inbound) wirft <see cref="DirectoryNotFoundException"/>.</summary>
    Task DeleteAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken);
}
