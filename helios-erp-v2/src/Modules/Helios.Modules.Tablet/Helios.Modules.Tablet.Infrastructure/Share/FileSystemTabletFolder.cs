using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Infrastructure.Share;

/// <summary>
/// Ordner der Schnittstelle im Dateisystem bzw. auf der Netzablage (<see cref="ITabletFolder"/>). Vor
/// jedem Zugriff verbindet <see cref="IShareConnector"/> die Freigabe mit dem Dienstkonto (Reg. C-072).
/// Jeder Name wird geprüft (<see cref="TabletPathGuard"/>): kein Schreiben ausserhalb der
/// konfigurierten Ordner, in den fremden Ordnern nur flache Namen. Im Probelauf werden die fremden
/// Ordner nur gelesen (7.2).
/// </summary>
/// <remarks>
/// Fehlt ein fremder Ordner («Dispo2XOR», «XOR2Dispo») oder ist er nicht erreichbar (Netzunterbruch,
/// falscher Pfad), ist das ein Fehler (<see cref="DirectoryNotFoundException"/>), nie eine leere Liste:
/// Sonst gälten alle Hindateien als abgeholt. Helios legt einen fremden Ordner auch nie an. Eigene
/// Ordner (Archiv, Fehler, Probe, Vergleich) dürfen fehlen; sie entstehen beim ersten Schreiben.
/// </remarks>
internal sealed class FileSystemTabletFolder(TabletOptions options, IShareConnector connector, IDateTimeProvider clock) : ITabletFolder
{
    /// <summary>So lange muss eine Datei unverändert liegen, bevor sie gelesen wird (5.5 Schritt 1).</summary>
    public static readonly TimeSpan StableAfter = TimeSpan.FromSeconds(5);

    /// <summary>Unterordner des Vergleichsordners für Hindateien.</summary>
    public const string CompareOutboundFolder = "Dispo2XOR";

    /// <summary>Unterordner des Vergleichsordners für Rückdateien.</summary>
    public const string CompareInboundFolder = "XOR2Dispo";

    public async Task<IReadOnlyList<TabletFolderEntry>> ListAsync(TabletFolderKind folder, CancellationToken cancellationToken)
    {
        var root = Root(folder);
        await using var connection = (await connector.ConnectAsync(root, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        return await Task.Run<IReadOnlyList<TabletFolderEntry>>(
            () =>
            {
                var directory = new DirectoryInfo(root);
                if (!directory.Exists)
                {
                    if (IsForeign(folder))
                    {
                        throw Missing(folder);
                    }

                    return [];
                }

                return directory.EnumerateFiles("*", SearchOption.TopDirectoryOnly)
                    .Select(file => new TabletFolderEntry(file.Name, file.LastWriteTimeUtc, file.Length))
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task WriteAtomicAsync(TabletFolderKind folder, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        EnsureWritable(folder);
        var root = Root(folder);
        var target = TabletPathGuard.Combine(root, fileName, AllowsSubfolders(folder));
        var temporary = Path.ChangeExtension(target, TabletFileNames.TemporaryExtension);
        if (string.Equals(temporary, target, StringComparison.OrdinalIgnoreCase))
        {
            temporary = target + TabletFileNames.TemporaryExtension;
        }

        await using var connection = (await connector.ConnectAsync(root, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        EnsureDirectory(folder, root, target);
        if (File.Exists(target))
        {
            throw new IOException($"Die Datei {Path.GetFileName(target)} liegt bereits im Ordner; sie wird nicht überschrieben.");
        }

        // Ein Rest eines abgebrochenen Schreibens gehört Helios und wird ersetzt.
        File.Delete(temporary);
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporary, target, overwrite: false);
    }

    public async Task<byte[]?> TryReadStableAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken)
    {
        var root = Root(folder);
        var path = TabletPathGuard.Combine(root, fileName, AllowsSubfolders(folder));
        await using var connection = (await connector.ConnectAsync(root, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            return null;
        }

        if (clock.UtcNow.UtcDateTime - info.LastWriteTimeUtc < StableAfter)
        {
            return null;
        }

        if (info.Length > ExportXmlReader.MaxFileBytes)
        {
            throw new InvalidDataException($"Die Datei {info.Name} ist zu gross.");
        }

        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 81920, FileOptions.Asynchronous);
            await using (stream.ConfigureAwait(false))
            {
                var buffer = new byte[stream.Length];
                await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
                return buffer;
            }
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (IOException)
        {
            // Die Datei ist noch offen (XOR schreibt direkt in die Zieldatei): später erneut.
            return null;
        }
    }

    public async Task MoveAsync(TabletFolderKind from, string fileName, TabletFolderKind to, string targetName, CancellationToken cancellationToken)
    {
        EnsureWritable(from);
        EnsureWritable(to);
        var sourceRoot = Root(from);
        var targetRoot = Root(to);
        var source = TabletPathGuard.Combine(sourceRoot, fileName, AllowsSubfolders(from));
        var target = TabletPathGuard.Combine(targetRoot, targetName, AllowsSubfolders(to));

        await using var sourceConnection = (await connector.ConnectAsync(sourceRoot, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        await using var targetConnection = (await connector.ConnectAsync(targetRoot, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        EnsureDirectory(to, targetRoot, target);
        if (File.Exists(target))
        {
            throw new IOException($"Die Datei {Path.GetFileName(target)} liegt bereits im Ziel; sie wird nicht überschrieben.");
        }

        File.Move(source, target, overwrite: false);
    }

    public async Task DeleteAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken)
    {
        EnsureWritable(folder);
        var root = Root(folder);
        var path = TabletPathGuard.Combine(root, fileName, AllowsSubfolders(folder));
        await using var connection = (await connector.ConnectAsync(root, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        if (!Directory.Exists(Path.GetDirectoryName(path)))
        {
            if (IsForeign(folder))
            {
                throw Missing(folder);
            }

            // Ein fehlender eigener Ordner enthält die Datei nicht: kein Fehler.
            return;
        }

        File.Delete(path);
    }

    /// <summary>Der eingestellte Ordner einer Art; geprüft auf einen vollständigen Pfad.</summary>
    internal string Root(TabletFolderKind folder)
    {
        var path = folder switch
        {
            TabletFolderKind.Outbound => options.OutboundFolder,
            TabletFolderKind.Inbound => options.InboundFolder,
            TabletFolderKind.Archive => options.ArchiveFolder,
            TabletFolderKind.Error => options.ErrorFolder,
            TabletFolderKind.DryRun => options.DryRunFolder,
            TabletFolderKind.CompareOutbound => Sub(options.CompareFolder, CompareOutboundFolder),
            TabletFolderKind.CompareInbound => Sub(options.CompareFolder, CompareInboundFolder),
            _ => throw new ArgumentOutOfRangeException(nameof(folder), folder, "Unbekannter Ordner."),
        };

        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidOperationException($"Der Ordner {folder} ist nicht eingestellt ({TabletOptions.SectionName}).");
        }

        if (!Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException($"Der Ordner {folder} ist kein vollständiger Pfad ({TabletOptions.SectionName}).");
        }

        return Path.GetFullPath(path);
    }

    private static string Sub(string root, string name) =>
        string.IsNullOrWhiteSpace(root) ? string.Empty : Path.Combine(root, name);

    private static bool IsForeign(TabletFolderKind folder) => folder is TabletFolderKind.Outbound or TabletFolderKind.Inbound;

    private static bool AllowsSubfolders(TabletFolderKind folder) => !IsForeign(folder);

    private static DirectoryNotFoundException Missing(TabletFolderKind folder) =>
        new($"Der Ordner {folder} fehlt oder ist nicht erreichbar ({TabletOptions.SectionName}); Helios legt ihn nicht an.");

    /// <summary>Ein fremder Ordner muss bestehen; in eigenen Ordnern wird der Zielordner angelegt.</summary>
    private static void EnsureDirectory(TabletFolderKind folder, string root, string target)
    {
        if (IsForeign(folder))
        {
            if (!Directory.Exists(root))
            {
                throw Missing(folder);
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    }

    private void EnsureWritable(TabletFolderKind folder)
    {
        if (options.DryRun && IsForeign(folder))
        {
            throw new InvalidOperationException($"Probelauf: Im Ordner {folder} wird nichts geschrieben, verschoben oder gelöscht.");
        }
    }
}

/// <summary>
/// Prüft Dateinamen gegen den eingestellten Ordner: keine absoluten Pfade, kein «..», keine
/// unerlaubten Zeichen, keine Gerätenamen; das Ergebnis liegt immer im Ordner.
/// </summary>
internal static class TabletPathGuard
{
    private static readonly HashSet<string> _reservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly char[] _invalidChars = [.. Path.GetInvalidFileNameChars().Union([':', '*', '?', '"', '<', '>', '|'])];

    /// <summary>Verbindet Ordner und Namen; <see cref="ArgumentException"/> bei einem unerlaubten Namen.</summary>
    /// <param name="root">Vollständiger Pfad des Ordners.</param>
    /// <param name="relativeName">Dateiname; mit <paramref name="allowSubfolders"/> auch «a/b/name».</param>
    /// <param name="allowSubfolders">Unterordner erlaubt (nur in eigenen Ordnern).</param>
    public static string Combine(string root, string relativeName, bool allowSubfolders)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (string.IsNullOrWhiteSpace(relativeName))
        {
            throw new ArgumentException("Der Dateiname fehlt.", nameof(relativeName));
        }

        if (Path.IsPathRooted(relativeName) || relativeName.Length > 400)
        {
            throw new ArgumentException("Der Dateiname ist unerlaubt.", nameof(relativeName));
        }

        var segments = relativeName.Split('/', '\\');
        if (!allowSubfolders && segments.Length != 1)
        {
            throw new ArgumentException("In diesem Ordner sind keine Unterordner erlaubt.", nameof(relativeName));
        }

        foreach (var segment in segments)
        {
            if (segment.Length == 0
                || segment.Length > 200
                || segment is "." or ".."
                || segment.IndexOfAny(_invalidChars) >= 0
                || segment.EndsWith(' ')
                || segment.EndsWith('.')
                || _reservedNames.Contains(Path.GetFileNameWithoutExtension(segment)))
            {
                throw new ArgumentException("Der Dateiname ist unerlaubt.", nameof(relativeName));
            }
        }

        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine([rootFull, .. segments]));
        if (!full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Der Dateiname führt aus dem Ordner hinaus.", nameof(relativeName));
        }

        return full;
    }
}
