using System.Text.Json;
using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Tabelle warehouse.wms_clients (Entwurf «WMS-Kern» 3.3): Lagerkunde mit Texten je Sprache (jsonb).
internal sealed class WmsClientConfiguration : IEntityTypeConfiguration<WmsClient>
{
    public const string TableName = "wms_clients";

    public void Configure(EntityTypeBuilder<WmsClient> builder)
    {
        builder.ConfigureWmsRow<WmsClient, WmsClientId>(TableName);

        builder.Property(client => client.Number).IsRequired();
        builder.Property(client => client.Abbreviation).IsWmsText(WmsValues.AbbreviationMaxLength);
        builder.Property(client => client.Name).IsWmsText(WmsValues.NameMaxLength);
        builder.Property(client => client.CustomerId).IsRequired();
        builder.Property(client => client.DepartmentId).IsRequired();
        builder.Property(client => client.BranchId).IsRequired();
        builder.Property(client => client.Email).IsWmsText(WmsValues.EmailMaxLength);
        builder.Property(client => client.Texts)
            .HasConversion(WmsClientTextsConversion.Converter, WmsClientTextsConversion.Comparer)
            .HasColumnType(WmsModelBuilding.JsonColumnType)
            .IsRequired();
        builder.Property(client => client.OrderGroup).IsWmsText(WmsValues.OrderGroupMaxLength);
        builder.Property(client => client.DefaultDistanceId).IsOptionalWmsReference();
        builder.Property(client => client.Notes).IsLongText();
        builder.Property(client => client.IsActive).IsRequired();

        builder.HasMany(client => client.Branches)
            .WithOne()
            .HasForeignKey(branch => branch.ClientId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(client => client.Branches).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Nummer eindeutig unter nicht gelöschten (WR-01).
        builder.HasIndex(client => new { client.TenantId, client.Number })
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);

        // Lagerkunden eines Kunden (Portal, Dossier).
        builder.HasIndex(client => new { client.TenantId, client.CustomerId });

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_client_branches (3.3): Sparten des Lagerkunden; Teil des Aggregats.
internal sealed class WmsClientBranchConfiguration : IEntityTypeConfiguration<WmsClientBranch>
{
    public const string TableName = "wms_client_branches";

    public void Configure(EntityTypeBuilder<WmsClientBranch> builder)
    {
        builder.ConfigureWmsRow<WmsClientBranch, WmsClientBranchId>(TableName);

        builder.Property(branch => branch.ClientId).IsWmsReference();
        builder.Property(branch => branch.Number).IsRequired();
        builder.Property(branch => branch.Abbreviation).IsWmsText(WmsValues.AbbreviationMaxLength);
        builder.Property(branch => branch.Name).IsWmsText(WmsValues.NameMaxLength);
        builder.Property(branch => branch.Notes).IsLongText();

        // Nummer eindeutig je Lagerkunde unter nicht gelöschten (deckt auch den Fremdschlüssel).
        builder.HasIndex(branch => new { branch.ClientId, branch.Number })
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);

        builder.HasLegacyIndex();
    }
}

/// <summary>Texte je Sprache als jsonb: <c>{"de": {"DisplayName": …, …}, "fr": …}</c>.</summary>
internal static class WmsClientTextsConversion
{
    public static readonly ValueConverter<WmsClientTexts, string> Converter = new(
        texts => Serialize(texts),
        json => Deserialize(json));

    public static readonly ValueComparer<WmsClientTexts> Comparer = new(
        (left, right) => Serialize(left) == Serialize(right),
        texts => Serialize(texts).GetHashCode(StringComparison.Ordinal),
        texts => Deserialize(Serialize(texts)));

    public static string Serialize(WmsClientTexts? texts)
    {
        var map = (texts ?? WmsClientTexts.Empty).ByLanguage
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
        return JsonSerializer.Serialize(map, WmsModelBuilding.JsonOptions);
    }

    public static WmsClientTexts Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return WmsClientTexts.Empty;
        }

        var map = JsonSerializer.Deserialize<Dictionary<string, WmsClientTextSet>>(json, WmsModelBuilding.JsonOptions);
        return map is null || map.Count == 0
            ? WmsClientTexts.Empty
            : new WmsClientTexts(map.ToDictionary(
                entry => entry.Key,
                entry => entry.Value ?? WmsClientTextSet.Empty,
                StringComparer.Ordinal));
    }
}
