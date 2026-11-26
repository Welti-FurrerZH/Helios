using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain.Format;

namespace Helios.Modules.Tablet.Application.Outbound;

/// <summary>
/// Zugangsdaten der Wurzel <c>IMPORT</c> (XF-01): Gespeichert wird der Inhalt immer mit leerem
/// <c>loginname</c> und <c>password</c> (<see cref="TabletOptions.ContentFileHeader"/>), damit sie weder
/// in <c>outbound_files.content</c> noch in einer Sicherung stehen. Sind sie im Geheimnisspeicher gesetzt,
/// kommen sie erst beim Schreiben in den Ordner dazu. Die Artikelliste hat keine solche Wurzel.
/// </summary>
public static class OutboundRootCredentials
{
    private static readonly byte[] _emptyElementEnd = " />"u8.ToArray();

    /// <summary>
    /// Die Bytes für den Ordner: der gespeicherte Inhalt, bei gesetzten Zugangsdaten mit ihnen in der
    /// Wurzel. Beginnt der Inhalt nicht genau mit der Wurzel ohne Zugangsdaten (andere Art, anderes
    /// <c>comp_id</c>), bleibt er unverändert.
    /// </summary>
    /// <param name="content">Gespeicherter Inhalt.</param>
    /// <param name="fileKind">Art der Datei (<see cref="TabletFileKinds"/>).</param>
    /// <param name="options">Die Einstellungen.</param>
    public static byte[] ForFolder(byte[] content, int fileKind, TabletOptions options)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        var header = options.FileHeader;
        if (fileKind == TabletFileKinds.Items || (string.IsNullOrEmpty(header.LoginName) && string.IsNullOrEmpty(header.Password)))
        {
            return content;
        }

        var stored = RootStart(options.ContentFileHeader);
        if (!content.AsSpan().StartsWith(stored))
        {
            return content;
        }

        return [.. RootStart(header), .. content.AsSpan(stored.Length)];
    }

    /// <summary>Anfang der Datei bis und mit dem letzten Attribut der Wurzel (ohne «&gt;» bzw. « /&gt;»).</summary>
    private static byte[] RootStart(TabletFileHeader header)
    {
        var empty = ImportXmlWriter.WriteUsers(header, []);
        return empty.AsSpan().EndsWith(_emptyElementEnd) ? empty[..^_emptyElementEnd.Length] : empty;
    }
}
