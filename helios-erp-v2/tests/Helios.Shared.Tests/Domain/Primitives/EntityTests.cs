using FluentAssertions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Shared.Tests.Domain.Primitives;

public sealed class EntityTests
{
    private sealed record TestOccurred(string Name) : DomainEvent;

    private sealed class Customer : AuditableEntity<Guid>
    {
        public Customer(Guid id, string name)
            : base(id)
        {
            Name = name;
        }

        public string Name { get; private set; }

        public void Rename(string name)
        {
            Name = name;
            RaiseDomainEvent(new TestOccurred(name));
        }
    }

    private sealed class Supplier : AggregateRoot<Guid>
    {
        public Supplier(Guid id)
            : base(id)
        {
        }
    }

    [Fact]
    public void Entities_WithSameIdAndType_AreEqual()
    {
        var id = Guid.NewGuid();

        var first = new Customer(id, "A");
        var second = new Customer(id, "B");

        first.Should().Be(second);
        (first == second).Should().BeTrue();
        first.GetHashCode().Should().Be(second.GetHashCode());
    }

    [Fact]
    public void Entities_WithDifferentIds_AreNotEqual()
    {
        var first = new Customer(Guid.NewGuid(), "A");
        var second = new Customer(Guid.NewGuid(), "A");

        first.Should().NotBe(second);
        (first != second).Should().BeTrue();
    }

    [Fact]
    public void Entities_OfDifferentTypes_AreNotEqual()
    {
        var id = Guid.NewGuid();

        var customer = new Customer(id, "A");
        var supplier = new Supplier(id);

        customer.Equals(supplier).Should().BeFalse();
    }

    [Fact]
    public void Equality_WithNull_ReturnsFalse()
    {
        var customer = new Customer(Guid.NewGuid(), "A");

        customer.Equals(null).Should().BeFalse();
        (customer == null).Should().BeFalse();
        (null == customer).Should().BeFalse();
    }

    [Fact]
    public void Operators_WithTwoNulls_AreEqual()
    {
        Customer? first = null;
        Customer? second = null;

        (first == second).Should().BeTrue();
    }

    [Fact]
    public void DomainEvents_AreEmptyByDefault()
    {
        new Customer(Guid.NewGuid(), "A").DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void RaiseDomainEvent_AddsEvent()
    {
        var customer = new Customer(Guid.NewGuid(), "A");

        customer.Rename("Neu");

        customer.DomainEvents.Should().HaveCount(1);
        customer.DomainEvents.Single().Should().BeOfType<TestOccurred>();
    }

    [Fact]
    public void ClearDomainEvents_RemovesAllEvents()
    {
        var customer = new Customer(Guid.NewGuid(), "A");
        customer.Rename("Eins");
        customer.Rename("Zwei");

        customer.DomainEvents.Should().HaveCount(2);

        customer.ClearDomainEvents();

        customer.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void DomainEvent_HasIdentityAndTimestamp()
    {
        var domainEvent = new TestOccurred("A");

        domainEvent.EventId.Should().NotBe(Guid.Empty);
        domainEvent.OccurredOn.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void AggregateRoot_HasVersionForOptimisticConcurrency()
    {
        new Supplier(Guid.NewGuid()).Version.Should().Be(0u);
    }

    [Fact]
    public void AuditableEntity_SetCreated_StoresMetadata()
    {
        var customer = new Customer(Guid.NewGuid(), "A");
        var now = DateTimeOffset.UtcNow;

        customer.SetCreated(now, "system");

        customer.CreatedAt.Should().Be(now);
        customer.CreatedBy.Should().Be("system");
        customer.ModifiedAt.Should().BeNull();
    }

    [Fact]
    public void AuditableEntity_SetModified_StoresMetadata()
    {
        var customer = new Customer(Guid.NewGuid(), "A");
        var now = DateTimeOffset.UtcNow;

        customer.SetModified(now, "hans");

        customer.ModifiedAt.Should().Be(now);
        customer.ModifiedBy.Should().Be("hans");
    }

    [Fact]
    public void AuditableEntity_MarkDeleted_SetsSoftDeleteFlags()
    {
        var customer = new Customer(Guid.NewGuid(), "A");
        var now = DateTimeOffset.UtcNow;

        customer.MarkDeleted(now, "hans");

        customer.IsDeleted.Should().BeTrue();
        customer.DeletedAt.Should().Be(now);
        customer.DeletedBy.Should().Be("hans");

        customer.RestoreDeleted();

        customer.IsDeleted.Should().BeFalse();
        customer.DeletedAt.Should().BeNull();
    }

    [Fact]
    public void AuditableEntity_SetTenant_StoresTenant()
    {
        var customer = new Customer(Guid.NewGuid(), "A");
        var tenant = TenantId.New();

        customer.SetTenant(tenant);

        customer.TenantId.Should().Be(tenant.Value);
    }
}
