using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Infrastructure.Persistence;

namespace Helios.Modules.Tablet.Infrastructure.Inbound;

/// <summary>
/// Dateiname eines Anhangs nachtragen (<see cref="ITabletAttachmentNames"/>, XR-30): über den
/// Änderungsverfolger des Moduls, gespeichert mit dem nächsten <c>SaveChanges</c> der Verbuchung. Kürzt wie
/// <see cref="TabletAttachment.Create"/> auf <see cref="TabletAttachment.FileNameMaxLength"/> Zeichen.
/// </summary>
/// <remarks>
/// Die Entität <see cref="TabletAttachment"/> kennt (noch) kein Umbenennen; sobald sie es kann, ruft diese
/// Klasse nur noch die Methode der Entität.
/// </remarks>
internal sealed class TabletAttachmentNames(TabletDbContext context) : ITabletAttachmentNames
{
    public void Rename(TabletAttachment attachment, string fileName)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var name = fileName.Trim();
        if (name.Length > TabletAttachment.FileNameMaxLength)
        {
            name = name[..TabletAttachment.FileNameMaxLength];
        }

        if (string.Equals(attachment.FileName, name, StringComparison.Ordinal))
        {
            return;
        }

        context.Entry(attachment).Property(entry => entry.FileName).CurrentValue = name;
    }
}
