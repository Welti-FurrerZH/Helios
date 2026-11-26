using System.Data.Common;
using FluentAssertions;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Infrastructure.OfferMailing;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Quotation.OfferMailing;

/// <summary>
/// Datenzugriff des Nachfassens (Paket O5) ohne Datenbank: Tabelle <c>quotation.offer_follow_ups</c>
/// im Modell und die Übersetzung der Abfragen. Eine Verbindung wird nie geöffnet.
/// </summary>
/// <remarks>Liegt bei den Tests des Hosts, weil das Testprojekt der Offerte die Infrastruktur nicht kennt.</remarks>
public sealed class OfferFollowUpPersistenceTests : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("a0000000-0000-4000-8000-000000000005");

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OfferFollowUpPersistenceTests()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(Tenant));

        var services = new ServiceCollection();
        services.AddSingleton(tenantContext);
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddDbContext<QuotationDbContext>(options => options
            .UseNpgsql("Host=model-only.invalid;Database=helios_model_only")
            .AddInterceptors(new NoConnection(), new CaptureCommand()));
        services.AddQuotationOfferMailing();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
    }

    private QuotationDbContext Context => _scope.ServiceProvider.GetRequiredService<QuotationDbContext>();

    private IOfferFollowUpRepository FollowUps => _scope.ServiceProvider.GetRequiredService<IOfferFollowUpRepository>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private IEntityType Entity() =>
        Context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(OfferFollowUp))
        ?? throw new InvalidOperationException("OfferFollowUp fehlt im Modell.");

    private static async Task<string> SqlOf(Func<Task> action)
    {
        var captured = await action.Should().ThrowAsync<CapturedCommandException>();
        return captured.Which.Sql;
    }

    [Fact]
    public void Die_Tabelle_liegt_im_Schema_quotation_mit_Namen_in_snake_case()
    {
        var entity = Entity();

        entity.GetSchema().Should().Be("quotation");
        entity.GetTableName().Should().Be("offer_follow_ups");
        var columns = entity.GetProperties().Select(property => property.GetColumnName()).ToList();
        columns.Should().Contain(
        [
            "id", "tenant_id", "source_offer_id", "source_number", "copy_offer_id", "copy_number", "department_id",
            "mail_text_id", "mail_text_block_id", "discount_percent", "run_date", "language", "sender", "reply_to",
            "recipient", "subject", "body", "attachment_template_id", "status", "attempts", "last_attempt_at",
            "sent_at", "last_error", "warnings", "created_at", "created_by", "is_deleted",
        ]);
        columns.Should().NotContain("can_send");
    }

    [Fact]
    public void Status_als_Name_Satz_mit_zwei_Stellen_und_Versionsmarke()
    {
        var entity = Entity();

        entity.FindProperty(nameof(OfferFollowUp.Status))!.GetProviderClrType().Should().Be<string>();
        entity.FindProperty(nameof(OfferFollowUp.DiscountPercent))!.GetScale().Should().Be(2);
        entity.FindProperty(nameof(OfferFollowUp.Body))!.GetMaxLength().Should().Be(OfferFollowUp.BodyMaxLength);
        entity.FindProperty(nameof(OfferFollowUp.Version))!.IsConcurrencyToken.Should().BeTrue();
    }

    [Fact]
    public void Indizes_fuer_Offerte_Kopie_und_offene_Mails()
    {
        var indexes = Entity().GetIndexes().Select(index => string.Join(",", index.Properties.Select(property => property.Name))).ToList();

        indexes.Should().Contain(["TenantId,SourceOfferId", "TenantId,CopyOfferId", "TenantId,Status"]);
    }

    [Fact]
    public async Task Die_Kandidaten_lassen_sich_uebersetzen()
    {
        var sql = await SqlOf(() => FollowUps.ListCandidateIdsAsync(new DateOnly(2026, 11, 11), new DateTimeOffset(2026, 4, 27, 0, 0, 0, TimeSpan.Zero), 500, CancellationToken.None));

        sql.Should().Contain("quotation.offers").And.Contain("ordered_at IS NULL").And.Contain("offer_date");
    }

    [Fact]
    public async Task Offene_Mails_und_das_Protokoll_einer_Offerte_lassen_sich_uebersetzen()
    {
        var pending = await SqlOf(() => FollowUps.ListPendingAsync(3, 100, CancellationToken.None));
        var forOffer = await SqlOf(() => FollowUps.ListAsync(OfferId.New(), 200, CancellationToken.None));

        pending.Should().Contain("quotation.offer_follow_ups").And.Contain("'Pending'");
        forOffer.Should().Contain("source_offer_id").And.Contain("copy_offer_id");
    }

    private sealed class CapturedCommandException(string sql) : Exception(sql)
    {
        public string Sql { get; } = sql;
    }

    /// <summary>Unterdrückt das Öffnen der Verbindung: Es wird nie eine Datenbank angesprochen.</summary>
    private sealed class NoConnection : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            InterceptionResult.Suppress();

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult.Suppress());
    }

    /// <summary>Hält den SQL-Text des ersten Befehls fest und bricht ihn ab.</summary>
    private sealed class CaptureCommand : DbCommandInterceptor
    {
        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
            throw new CapturedCommandException(command.CommandText);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default) =>
            throw new CapturedCommandException(command.CommandText);
    }
}
