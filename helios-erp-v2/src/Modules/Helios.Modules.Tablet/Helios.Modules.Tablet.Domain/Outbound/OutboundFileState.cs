using System.Text.RegularExpressions;
using Helios.Modules.Tablet.Domain.Format;

namespace Helios.Modules.Tablet.Domain.Outbound;

/// <summary>Eine Datei in einem Übergabeordner (nur oberste Ebene).</summary>
/// <param name="Name">Dateiname ohne Pfad.</param>
/// <param name="LastWriteUtc">Letzte Änderung (UTC).</param>
/// <param name="SizeBytes">Grösse in Bytes.</param>
public sealed record TabletFolderEntry(string Name, DateTime LastWriteUtc, long SizeBytes);

/// <summary>Zustand einer Hindatei (Spalte <c>outbound_files.state</c>, Entwurf 3.2).</summary>
public static class TabletOutboundFileStates
{
    /// <summary>Erzeugt, noch nicht im Ordner.</summary>
    public const int Created = 1;

    /// <summary>Als <c>*.xml</c> im Ordner geschrieben.</summary>
    public const int Written = 2;

    /// <summary>Von XOR abgeholt (keine Namensform mehr im Ordner).</summary>
    public const int PickedUp = 3;

    /// <summary>Hängt: zu lange im Ordner oder als <c>retry</c> umbenannt.</summary>
    public const int Stuck = 4;

    /// <summary>Von einem Benutzer zurückgezogen.</summary>
    public const int Withdrawn = 5;

    /// <summary>Schreiben gescheitert.</summary>
    public const int Failed = 6;

    /// <summary><c>true</c> für einen bekannten Zustand.</summary>
    public static bool IsValid(int state) => state is >= Created and <= Failed;
}

/// <summary>
/// Leitet aus den Dateinamen im Ordner «Dispo2XOR» den Zustand einer geschriebenen Hindatei ab
/// (Entwurf 5.4). XOR benennt eine Datei <c>N.xml</c> beim Lesen in <c>N.xml.imp</c> um, eine
/// gescheiterte im nächsten Durchgang in <c>Nretry.xml</c> (<c>XM:103-143</c>); daraus wird wieder
/// <c>Nretry.xml.imp</c>, <c>Nretryretry.xml</c> usw. Gelöscht wird nur eine gelungene Datei.
/// </summary>
public static partial class OutboundFileState
{
    /// <summary>
    /// Zustand einer Datei im Zustand 2 oder 4: 3 (abgeholt), wenn keine Namensform mehr im Ordner
    /// liegt; 4 (hängt), wenn eine Namensform <c>retry</c> enthält oder die Datei seit mindestens
    /// <paramref name="stuckAfterMinutes"/> Minuten liegt; sonst 2.
    /// </summary>
    /// <param name="fileName">Geschriebener Name, z. B. <c>Import_1_200001.xml</c>.</param>
    /// <param name="folder">Inhalt des Ordners.</param>
    /// <param name="writtenAt">Zeitpunkt des Schreibens (UTC).</param>
    /// <param name="now">Jetzt (UTC).</param>
    /// <param name="stuckAfterMinutes">Frist in Minuten (<c>StuckAfterMinutes</c>), mindestens 1.</param>
    public static int Evaluate(string fileName, IReadOnlyList<TabletFolderEntry> folder, DateTime writtenAt, DateTime now, int stuckAfterMinutes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentOutOfRangeException.ThrowIfLessThan(stuckAfterMinutes, 1);

        var forms = FindForms(fileName, folder);
        if (forms.Count == 0)
        {
            return TabletOutboundFileStates.PickedUp;
        }

        if (forms.Any(entry => entry.Name.Contains("retry", StringComparison.OrdinalIgnoreCase)))
        {
            return TabletOutboundFileStates.Stuck;
        }

        return now - writtenAt >= TimeSpan.FromMinutes(stuckAfterMinutes)
            ? TabletOutboundFileStates.Stuck
            : TabletOutboundFileStates.Written;
    }

    /// <summary>
    /// Alle Namensformen der Datei im Ordner: <c>N.xml</c>, <c>N.xml.imp</c>, <c>N(retry)*.xml</c> und
    /// <c>N(retry)*.xml.imp</c> (Gross-/Kleinschreibung egal). <c>N.tmp</c> zählt nicht. Ein anderer
    /// Name, der nur mit <c>N</c> beginnt (z. B. <c>Import_1_20.xml</c> zu <c>Import_1_2.xml</c>), zählt nicht.
    /// </summary>
    public static IReadOnlyList<TabletFolderEntry> FindForms(string fileName, IReadOnlyList<TabletFolderEntry> folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(folder);

        var baseName = TabletFileNames.BaseName(fileName);
        return folder
            .Where(entry => entry.Name.Length > baseName.Length
                && entry.Name.StartsWith(baseName, StringComparison.OrdinalIgnoreCase)
                && SuffixPattern().IsMatch(entry.Name[baseName.Length..]))
            .ToList();
    }

    /// <summary>
    /// <c>true</c>, wenn der Name im Ordner keine Namensform einer der eigenen Dateien ist, aber von XOR
    /// gelesen würde (<c>*.xml</c>, <c>*.imp</c>): Schutz gegen einen zweiten Schreiber (5.4, 7.2).
    /// </summary>
    public static bool IsForeign(TabletFolderEntry entry, IReadOnlyCollection<string> ownFileNames)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(ownFileNames);

        var visible = entry.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
            || entry.Name.EndsWith(".imp", StringComparison.OrdinalIgnoreCase);
        if (!visible)
        {
            return false;
        }

        return !ownFileNames.Any(own => FindForms(own, [entry]).Count > 0);
    }

    [GeneratedRegex(@"^(retry)*\.xml(\.imp)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SuffixPattern();
}
