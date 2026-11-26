using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.Shared.Infrastructure.Persistence;

/// <summary>
/// Basisklasse der Modul-DbContexts. Jedes Modul besitzt genau ein Schema.
/// </summary>
/// <remarks>
/// Einheitlich für alle Module:
/// <list type="bullet">
/// <item>Tabellen-, Spalten-, Schlüssel- und Indexnamen in snake_case.</item>
/// <item>Abfragefilter: gelöschte Zeilen und Zeilen anderer Mandanten sind unsichtbar.</item>
/// <item>Ein Versionskonflikt beim Speichern wird als <see cref="ConcurrencyConflictException"/> gemeldet.
/// Vorher verwirft der Kontext seine ausstehenden Änderungen: Sie sind veraltet, und ein späteres
/// Speichern im selben Ablauf (z. B. ein Befehl, der einen anderen Befehl über einen Adapter
/// aufgerufen und dessen Konflikt aufgefangen hat) darf sie nicht noch einmal versuchen.</item>
/// </list>
/// </remarks>
public abstract partial class HeliosDbContext : DbContext, IUnitOfWork
{
    private readonly ITenantContext _tenantContext;

    protected HeliosDbContext(DbContextOptions options, ITenantContext tenantContext)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    /// <summary>Schema des Moduls, z. B. <c>finance</c>.</summary>
    protected abstract string Schema { get; }

    /// <summary>
    /// Mandant der laufenden Anfrage. Ohne Mandant ist keine mandantengebundene Zeile sichtbar.
    /// Wird von den Abfragefiltern bei jeder Abfrage neu gelesen.
    /// </summary>
    public Guid CurrentTenantId => _tenantContext.HasTenant ? _tenantContext.CurrentTenant.Value : Guid.Empty;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            ApplyRowFilter(modelBuilder, entityType);
            ApplySnakeCase(entityType);
        }
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            var entry = exception.Entries.Count > 0 ? exception.Entries[0] : null;
            var entityType = entry?.Metadata.ClrType.Name ?? "Datensatz";
            var id = entry?.Properties.FirstOrDefault(property => property.Metadata.IsPrimaryKey())?.CurrentValue ?? "?";
            ChangeTracker.Clear();
            throw new ConcurrencyConflictException(entityType, id, exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException
        {
            SqlState: Npgsql.PostgresErrorCodes.UniqueViolation or Npgsql.PostgresErrorCodes.ExclusionViolation,
        })
        {
            // Zwei gleichzeitige Anfragen haben die Prüfung im Handler beide bestanden; die Datenbank
            // lässt nur eine zu. Für die zweite ist das ein Konflikt mit dem aktuellen Stand.
            var entry = exception.Entries.Count > 0 ? exception.Entries[0] : null;
            var entityType = entry?.Metadata.ClrType.Name ?? "Datensatz";
            var id = entry?.Properties.FirstOrDefault(property => property.Metadata.IsPrimaryKey())?.CurrentValue ?? "?";
            ChangeTracker.Clear();
            throw new ConcurrencyConflictException(entityType, id, exception);
        }
    }

    private void ApplyRowFilter(ModelBuilder modelBuilder, IMutableEntityType entityType)
    {
        var clrType = entityType.ClrType;
        var softDeletable = typeof(ISoftDeletable).IsAssignableFrom(clrType);
        var tenantScoped = typeof(ITenantScoped).IsAssignableFrom(clrType);
        if (!softDeletable && !tenantScoped)
        {
            return;
        }

        // entity => !entity.IsDeleted && entity.TenantId == this.CurrentTenantId
        var parameter = Expression.Parameter(clrType, "entity");
        Expression? body = null;

        if (softDeletable)
        {
            body = Expression.Not(Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted)));
        }

        if (tenantScoped)
        {
            var tenantMatches = Expression.Equal(
                Expression.Property(parameter, nameof(ITenantScoped.TenantId)),
                Expression.Property(Expression.Constant(this), nameof(CurrentTenantId)));
            body = body is null ? tenantMatches : Expression.AndAlso(body, tenantMatches);
        }

        modelBuilder.Entity(clrType).HasQueryFilter(Expression.Lambda(body!, parameter));
    }

    private static void ApplySnakeCase(IMutableEntityType entityType)
    {
        var tableName = entityType.GetTableName();
        if (tableName is not null)
        {
            entityType.SetTableName(ToSnakeCase(tableName));
        }

        foreach (var property in entityType.GetProperties())
        {
            // Die Versionsmarke liegt auf der Systemspalte xmin; ihren Namen setzt der Npgsql-Provider.
            if (property.IsConcurrencyToken && property.ClrType == typeof(uint))
            {
                continue;
            }

            property.SetColumnName(ToSnakeCase(property.GetColumnName()));
        }

        foreach (var key in entityType.GetKeys())
        {
            key.SetName(ToSnakeCase(key.GetName()));
        }

        foreach (var foreignKey in entityType.GetForeignKeys())
        {
            foreignKey.SetConstraintName(ToSnakeCase(foreignKey.GetConstraintName()));
        }

        foreach (var index in entityType.GetIndexes())
        {
            index.SetDatabaseName(ToSnakeCase(index.GetDatabaseName()));
        }
    }

    private static string? ToSnakeCase(string? name) =>
        string.IsNullOrEmpty(name)
            ? name
            : UpperAfterLowerRegex().Replace(name, "$1_$2").ToLowerInvariant();

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex UpperAfterLowerRegex();
}
