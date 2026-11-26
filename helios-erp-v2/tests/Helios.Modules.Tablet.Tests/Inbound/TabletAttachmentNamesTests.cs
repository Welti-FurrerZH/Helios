using FluentAssertions;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Infrastructure;
using Helios.Modules.Tablet.Infrastructure.Inbound;
using Helios.Modules.Tablet.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>
/// Der Name eines Anhangs wird mit der Verbuchung gespeichert (Schlussprüfung Welle 8, Befund 12; XR-30):
/// über den Änderungsverfolger, ohne Datenbank. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class TabletAttachmentNamesTests
{
    private static readonly byte[] Pdf = [.. "%PDF-1.4 "u8.ToArray(), .. new byte[80]];

    private static TabletDbContext CreateContext()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(false);
        var options = new DbContextOptionsBuilder<TabletDbContext>()
            .UseNpgsql("Host=model-only.invalid;Database=helios_model_only")
            .Options;
        return new TabletDbContext(options, tenantContext);
    }

    private static TabletAttachment Attachment() =>
        TabletAttachment.Create(Guid.NewGuid(), Guid.NewGuid(), null, TabletAttachmentKinds.Document, "300-00017-A2-Anhang.pdf", "application/pdf", Pdf);

    [Fact]
    public void Der_neue_Name_ist_gesetzt_und_als_geaendert_verfolgt()
    {
        using var context = CreateContext();
        var attachment = Attachment();
        context.Attach(attachment);
        ITabletAttachmentNames names = new TabletAttachmentNames(context);

        names.Rename(attachment, "  Muster AG_26.11.2026_300-00017-A2-Anhang.pdf ");

        attachment.FileName.Should().Be("Muster AG_26.11.2026_300-00017-A2-Anhang.pdf");
        var entry = context.Entry(attachment);
        entry.Property(row => row.FileName).IsModified.Should().BeTrue("gespeichert wird mit dem SaveChanges der Verbuchung");
        entry.State.Should().Be(EntityState.Modified);
        entry.Property(row => row.Content).IsModified.Should().BeFalse("der Inhalt bleibt, wie er ist");
    }

    [Fact]
    public void Zu_lange_Namen_werden_wie_beim_Anlegen_gekuerzt_gleiche_Namen_aendern_nichts()
    {
        using var context = CreateContext();
        var attachment = Attachment();
        context.Attach(attachment);
        var names = new TabletAttachmentNames(context);

        names.Rename(attachment, "300-00017-A2-Anhang.pdf");
        context.Entry(attachment).State.Should().Be(EntityState.Unchanged);

        names.Rename(attachment, new string('a', 250) + ".pdf");
        attachment.FileName.Should().HaveLength(TabletAttachment.FileNameMaxLength);
    }

    [Fact]
    public void Der_Eingang_traegt_die_Umsetzung_ein()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<ITenantContext>());
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddSingleton<AuditingInterceptor>();
        services.AddTabletInfrastructure("Host=model-only.invalid;Database=helios_model_only");
        services.AddTabletInbound();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<ITabletAttachmentNames>().Should().BeOfType<TabletAttachmentNames>();
    }
}
