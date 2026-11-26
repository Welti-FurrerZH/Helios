using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Tablet;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Tablet;

/// <summary>
/// Schlussprüfung Welle 8, Befund 2: Die Auswahl der markierten Etappen (<c>ListTabletMarkedTasks</c>,
/// <c>ListTabletAutoCloseTasks</c>) braucht unter 422'000 Etappen den Teilindex
/// <see cref="OrderTabletRegistration.MarkedIndexName"/>. Modell ohne Datenbank; eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class OrderTabletIndexTests
{
    [Fact]
    public void Teilindex_der_markierten_Etappen_auf_Mandant_und_Datum_von()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(false);
        var options = new DbContextOptionsBuilder<OrderDbContext>()
            .UseNpgsql("Host=model-only.invalid;Database=helios_model_only")
            .Options;
        using var context = new OrderDbContext(options, tenantContext);
        var model = context.GetService<IDesignTimeModel>().Model;
        var task = model.FindEntityType(typeof(OrderTask)) ?? throw new InvalidOperationException("OrderTask fehlt im Modell.");

        var index = task.GetIndexes().SingleOrDefault(candidate => candidate.GetDatabaseName() == OrderTabletRegistration.MarkedIndexName);

        index.Should().NotBeNull("die Abfragen des Tablets beginnen bei diesem Teilindex");
        index!.Properties.Select(property => property.GetColumnName()).Should().Equal("tenant_id", "date_from");
        index.GetFilter().Should().Be("transfer_status = 1 AND is_deleted = false");
        index.IsUnique.Should().BeFalse();
    }
}
