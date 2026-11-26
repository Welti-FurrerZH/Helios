using FluentAssertions;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Feedback;
using Helios.Modules.Order.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking.Internal;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Feedback.Domain;

/// <summary>
/// Datenzugriff des Fundaments der Rückmeldung ohne Datenbank: Tabellen, Spalten, Indizes und Filter
/// des Modells (Entwurf Rückmeldung 3.3 bis 3.6), die Registrierung, die Übersetzung der Abfragen in
/// SQL und das weiche Löschen. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class FeedbackPersistenceTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-00000000aaaa");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    private static readonly string[] AuditColumns =
    [
        "id", "xmin", "tenant_id", "created_at", "created_by", "modified_at", "modified_by", "is_deleted", "deleted_at", "deleted_by",
    ];

    // ---- Modell ----------------------------------------------------------------------------------

    [Fact]
    public void Die_drei_Tabellen_liegen_im_Schema_orders()
    {
        using var context = OrderModelTests.CreateContext();
        var model = DesignModel(context);

        Table<OrderTaskReport>(model).Should().Be(("orders", "order_task_reports"));
        Table<OrderTaskReportResource>(model).Should().Be(("orders", "order_task_report_resources"));
        Table<OrderPositionReport>(model).Should().Be(("orders", "order_position_reports"));
    }

    /// <summary>
    /// Die Spalten nach Entwurf 3.3 bis 3.5. Nicht geführt werden Zuschläge und Spesen (Reg. C-061),
    /// Rapportnummer, Fremdwährung und die Abschriften von Menge, Liefermenge und Faktor (W-Rm-04 bis
    /// W-Rm-06); damit entfällt auch F-Rm-16 («Preis FW = Preis» in allen Zeilen).
    /// </summary>
    [Fact]
    public void Die_Tabellen_haben_genau_die_Spalten_des_Entwurfs()
    {
        using var context = OrderModelTests.CreateContext();
        var model = DesignModel(context);

        Columns<OrderTaskReport>(model).Should().BeEquivalentTo(AuditColumns.Concat(
        [
            "task_id", "order_id", "status", "is_automatic", "description", "date_from", "date_to", "time_from", "time_to", "revision", "legacy_id",
        ]));
        Columns<OrderTaskReportResource>(model).Should().BeEquivalentTo(AuditColumns.Concat(
        [
            "report_id", "task_id", "assignment_id", "resource_kind", "resource_id", "function_id", "date_from", "date_to", "time_from", "time_to",
            "hours_worked", "kilometres", "break_hours", "invoice_id", "is_payroll_transferred", "payroll_transferred_at", "origin", "legacy_id",
        ]));
        Columns<OrderPositionReport>(model).Should().BeEquivalentTo(AuditColumns.Concat(
        [
            "order_id", "task_id", "position_id", "item_id", "item_number", "item_name", "group_type_number",
            "amortized_quantity", "unit_price", "amount", "legacy_id",
        ]));
    }

    [Fact]
    public void Mengen_haben_10_2_Geld_18_2_und_das_Uebertragungsdatum_keine_Zeitzone()
    {
        using var context = OrderModelTests.CreateContext();
        var model = DesignModel(context);
        var row = Entity<OrderTaskReportResource>(model);
        var position = Entity<OrderPositionReport>(model);

        foreach (var name in new[] { "HoursWorked", "Kilometres", "BreakHours" })
        {
            Scale(row, name).Should().Be((10, 2), name);
        }

        Scale(position, "AmortizedQuantity").Should().Be((10, 2));
        Scale(position, "UnitPrice").Should().Be((18, 2));
        Scale(position, "Amount").Should().Be((18, 2));
        row.FindProperty("PayrollTransferredAt")!.GetColumnType().Should().Be("timestamp without time zone");
        Entity<OrderTaskReport>(model).FindProperty("Description")!.GetMaxLength().Should().Be(4000);
        position.FindProperty("ItemNumber")!.GetMaxLength().Should().Be(50);
        position.FindProperty("ItemName")!.GetMaxLength().Should().Be(500);
    }

    [Fact]
    public void Jede_Zeile_traegt_ihre_eigene_Versionsmarke()
    {
        using var context = OrderModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var type in new[] { typeof(OrderTaskReport), typeof(OrderTaskReportResource), typeof(OrderPositionReport) })
        {
            var version = model.FindEntityType(type)!.FindProperty("Version")!;
            version.IsConcurrencyToken.Should().BeTrue(type.Name);
            version.GetColumnName().Should().Be("xmin", type.Name);
        }
    }

    [Fact]
    public void Je_Etappe_hoechstens_eine_nicht_geloeschte_Rueckmeldung()
    {
        using var context = OrderModelTests.CreateContext();
        var reports = Entity<OrderTaskReport>(DesignModel(context));

        var perTask = Index(reports, "TenantId", "TaskId");
        perTask.IsUnique.Should().BeTrue();
        perTask.GetFilter().Should().Be("is_deleted = false");
        LegacyIndex(reports);
        Index(reports, "OrderId").IsUnique.Should().BeFalse();
        Index(reports, "TaskId").IsUnique.Should().BeFalse();
    }

    [Fact]
    public void Ist_Zeilen_haben_die_Indizes_aus_3_6()
    {
        using var context = OrderModelTests.CreateContext();
        var rows = Entity<OrderTaskReportResource>(DesignModel(context));

        var perDay = Index(rows, "ReportId", "ResourceKind", "ResourceId", "DateFrom");
        perDay.IsUnique.Should().BeTrue("RF-36: je Rückmeldung dieselbe Ressource am selben Tag nur einmal");
        perDay.GetFilter().Should().Be("is_deleted = false");
        perDay.GetDatabaseName().Should().Be("ux_order_task_report_resources_report_resource_day");

        Index(rows, "ReportId").IsUnique.Should().BeFalse();
        Index(rows, "TaskId").IsUnique.Should().BeFalse();
        Index(rows, "InvoiceId").IsUnique.Should().BeFalse();
        Index(rows, "AssignmentId").IsUnique.Should().BeFalse();
        Index(rows, "TenantId", "ResourceKind", "ResourceId", "DateFrom").IsUnique.Should().BeFalse("Stunden je Ressource und Monat");
        LegacyIndex(rows);
    }

    /// <summary>PostgreSQL kürzt Namen über 63 Zeichen; kein Name der drei Tabellen darf so lang sein.</summary>
    [Fact]
    public void Kein_Name_ist_laenger_als_63_Zeichen()
    {
        using var context = OrderModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var type in new[] { typeof(OrderTaskReport), typeof(OrderTaskReportResource), typeof(OrderPositionReport) })
        {
            var entity = model.FindEntityType(type)!;
            var names = entity.GetIndexes().Select(index => index.GetDatabaseName())
                .Concat(entity.GetForeignKeys().Select(foreignKey => foreignKey.GetConstraintName()))
                .Concat(entity.GetKeys().Select(key => key.GetName()))
                .Append(entity.GetTableName());

            names.Should().OnlyContain(name => name != null && name.Length <= 63 && !name.Contains('~'), type.Name);
        }
    }

    [Fact]
    public void Je_Position_hoechstens_eine_nicht_geloeschte_Amortisationszeile()
    {
        using var context = OrderModelTests.CreateContext();
        var reports = Entity<OrderPositionReport>(DesignModel(context));

        var perPosition = Index(reports, "TenantId", "PositionId");
        perPosition.IsUnique.Should().BeTrue();
        perPosition.GetFilter().Should().Be("is_deleted = false AND position_id IS NOT NULL", "Zusatzpositionen ohne Position gibt es beliebig viele");
        Index(reports, "TaskId").IsUnique.Should().BeFalse();
        Index(reports, "OrderId").IsUnique.Should().BeFalse();
        LegacyIndex(reports);
    }

    [Fact]
    public void Fremdschluessel_zeigen_auf_Auftrag_Etappe_Position_und_Zuteilung_ohne_Kaskade()
    {
        using var context = OrderModelTests.CreateContext();
        var model = DesignModel(context);

        Principals<OrderTaskReport>(model).Should().BeEquivalentTo([typeof(OrderTask), typeof(OrderEntry)]);
        Principals<OrderTaskReportResource>(model).Should().BeEquivalentTo([typeof(OrderTaskReport), typeof(OrderTask), typeof(OrderTaskAssignment)]);
        Principals<OrderPositionReport>(model).Should().BeEquivalentTo([typeof(OrderEntry), typeof(OrderTask), typeof(OrderPosition)]);

        var cascades = new[] { typeof(OrderTaskReport), typeof(OrderTaskReportResource), typeof(OrderPositionReport) }
            .SelectMany(type => model.FindEntityType(type)!.GetForeignKeys())
            .Where(foreignKey => foreignKey.DeleteBehavior == DeleteBehavior.Cascade)
            .Select(foreignKey => (foreignKey.DeclaringEntityType.ClrType, foreignKey.PrincipalEntityType.ClrType));
        cascades.Should().Equal((typeof(OrderTaskReportResource), typeof(OrderTaskReport)));
    }

    /// <summary>
    /// Berichtigt F-Rm-11: Das Original liest gespeicherte Amortisationszeilen mit der festen Firma 1,
    /// Vorschläge mit der Firma des Benutzers. Hier trägt jede Tabelle den Filter auf Mandant und
    /// «nicht gelöscht».
    /// </summary>
    [Fact]
    public void Jede_Tabelle_filtert_auf_Mandant_und_nicht_geloescht()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        foreach (var sql in new[]
        {
            context.Set<OrderTaskReport>().ToQueryString(),
            context.Set<OrderPositionReport>().ToQueryString(),
            context.Set<OrderTaskReportResource>().ToQueryString(),
        })
        {
            sql.Should().Contain("is_deleted").And.Contain("tenant_id = @");
        }

        context.Set<OrderTaskReport>().ToQueryString()
            .Should().Contain("order_task_report_resources", "die Ist-Zeilen werden immer mitgeladen");
    }

    // ---- Registrierung ---------------------------------------------------------------------------

    [Fact]
    public void Repositories_und_Lesesicht_sind_eingetragen()
    {
        var services = new ServiceCollection().AddOrderFeedbackFoundation();

        Registered<IOrderTaskReportRepository, OrderTaskReportRepository>(services);
        Registered<IOrderPositionReportRepository, OrderPositionReportRepository>(services);
        Registered<IOrderFeedbackReader, OrderFeedbackReader>(services);
        services.Should().HaveCount(3);
    }

    // ---- Abfragen --------------------------------------------------------------------------------

    /// <summary>
    /// Berichtigt F-Rm-09: Im Original scheitert die Suche nur mit «Datum bis» an einer schliessenden
    /// Klammer ohne öffnende. Hier wirkt «bis» allein als «Datum von der Etappe ≤ bis» (RF-21).
    /// </summary>
    [Fact]
    public void Suche_nur_mit_Datum_bis_wird_zu_gueltigem_SQL()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderFeedbackReader(context);

        var matches = reader.TaskMatches(new FeedbackTaskCriteria(25, 29, null, null, null, new DateOnly(2026, 12, 31)));
        var sql = reader.TaskPage(matches, 0, 50).ToQueryString();

        sql.Should().Contain("date_from <= @", "nur «bis»: «Datum von» der Etappe ≤ bis");
        sql.Should().NotContain("date_to <=", "«Datum bis» der Etappe wirkt nur, wenn «von» und «bis» gesetzt sind").And.NotContain("date_to IS NULL");
        sql.Should().Contain("status >= @").And.Contain("status <= @");
        Balanced(sql);
    }

    [Fact]
    public void Suche_mit_von_und_bis_laesst_Etappen_ohne_Datum_bis_gelten()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderFeedbackReader(context);

        var both = reader.TaskMatches(new FeedbackTaskCriteria(30, 40, null, null, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))).ToQueryString();
        var onlyFrom = reader.TaskMatches(new FeedbackTaskCriteria(30, 40, null, null, new DateOnly(2026, 12, 1), null)).ToQueryString();
        var none = reader.TaskMatches(new FeedbackTaskCriteria(15, 29, null, null, null, null)).ToQueryString();

        both.Should().Contain("date_from >= @").And.Contain("date_to IS NULL").And.Contain("date_to <= @");
        onlyFrom.Should().Contain("date_from = @").And.NotContain("date_to <= @");
        none.Should().NotContain("date_from >=").And.NotContain("date_from <=").And.NotContain("date_from = @");
    }

    /// <summary>RF-22: kein Filter auf den Bereich; RF-23: Auftragsnummer, dann Etappennummer.</summary>
    [Fact]
    public void Suche_filtert_Auftragsnummer_und_Dossier_aber_nie_den_Bereich_und_sortiert_nach_Nummern()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderFeedbackReader(context);
        var criteria = new FeedbackTaskCriteria(25, 29, 300_001, Guid.NewGuid(), null, null);

        var sql = reader.TaskPage(reader.TaskMatches(criteria), 100, 50).ToQueryString();

        sql.Should().Contain("number = @").And.Contain("dossier_id = @");
        sql.Should().NotContain("department_id =", "die Suche zeigt alle Bereiche");
        sql.Should().Contain("ORDER BY").And.Contain("LIMIT").And.Contain("OFFSET");
        sql.Should().Contain("order_task_reports", "Kennzeichen «hat Rückmeldung»");
        sql.Should().Contain("source_order_id", "Referenz Auftrags-Nr.");
        sql.Should().Contain("customer_time_from", "die Trefferliste zeigt die Kunden-Zeit");
        Balanced(sql);
    }

    /// <summary>RF-02: Arten 1 und 3, keine Lagermiete, noch keine Amortisationszeile.</summary>
    [Fact]
    public void Vorschlagszeilen_sind_Material_ohne_Amortisationszeile()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderFeedbackReader(context);
        var order = Guid.NewGuid();

        var byOrder = reader.MaterialPositions(new FeedbackPositionCriteria(null, order, Guid.NewGuid())).ToQueryString();
        var byDossier = reader.MaterialPositions(new FeedbackPositionCriteria(Guid.NewGuid(), null, Guid.NewGuid())).ToQueryString();

        byOrder.Should().Contain("group_type_number IN (1, 3)");
        byOrder.Should().Contain("is_warehouse_rent").And.Contain("NOT EXISTS").And.Contain("order_position_reports");
        byOrder.Should().Contain("ORDER BY");
        Occurrences(byOrder, "@").Should().BeGreaterThan(Occurrences(byDossier, "@"), "die Etappe wirkt nur zusammen mit dem Auftrag (RF-01)");
        byDossier.Should().Contain("dossier_id = @");
        Balanced(byOrder);
    }

    [Fact]
    public async Task Ohne_Dossier_und_ohne_Auftrag_erscheint_nichts()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderFeedbackReader(context);
        var repository = new OrderPositionReportRepository(context, Substitute.For<ICurrentUser>(), Substitute.For<IDateTimeProvider>());
        var nothing = new FeedbackPositionCriteria(null, null, Guid.NewGuid());

        // Keine Abfrage, also auch keine Verbindung: RF-01.
        (await reader.ListMaterialPositionsAsync(nothing, 2000)).Should().BeEmpty();
        (await repository.ListAsync(nothing, 2000)).Should().BeEmpty();
        (await repository.ListAsync(new FeedbackPositionCriteria(Guid.Empty, Guid.Empty, null), 2000)).Should().BeEmpty();
        (await reader.ListAmortizationLinesAsync(new AmortizationFilter(null, new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1), null, null, null), 5000))
            .Should().BeEmpty("«bis» vor «von» trifft nichts");
    }

    [Fact]
    public void Gespeicherte_Zeilen_werden_nach_Auftrag_Etappe_und_Artikeltext_gelesen()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var repository = new OrderPositionReportRepository(context, Substitute.For<ICurrentUser>(), Substitute.For<IDateTimeProvider>());

        var sql = repository.ListQuery(new FeedbackPositionCriteria(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())).ToQueryString();

        sql.Should().Contain("dossier_id = @").And.Contain("order_id = @").And.Contain("task_id = @");
        sql.Should().Contain("ORDER BY").And.Contain("item_name");
        sql.Should().NotContain("is_warehouse_rent", "gespeicherte Zeilen erscheinen auch mit Lagermiete (RF-05)");
        Occurrences(sql, "tenant_id = @").Should().Be(3, "Mandant für Zeile, Etappe und Auftrag (F-Rm-11)");
        Balanced(sql);
    }

    /// <summary>
    /// Berichtigt F-Rm-15: Das Original verwirft den im Druckdialog gewählten Bereich. Hier wirkt er
    /// als Filter auf den Bereich des Auftrags (RF-12).
    /// </summary>
    [Fact]
    public void Druck_filtert_Zeitraum_Bereich_Dossier_Auftrag_und_Etappe()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderFeedbackReader(context);
        var from = new DateOnly(2000, 1, 1);
        var to = new DateOnly(2026, 12, 2);

        var all = reader.AmortizationRows(new AmortizationFilter(null, from, to, null, null, null)).ToQueryString();
        var narrowed = reader.AmortizationRows(new AmortizationFilter(Guid.NewGuid(), from, to, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())).ToQueryString();

        all.Should().Contain("date_from >= @").And.Contain("date_from <= @");
        all.Should().Contain("group_type_number IN (1, 3)").And.Contain("is_warehouse_rent");
        all.Should().NotContain("department_id = @");
        narrowed.Should().Contain("department_id = @", "der Bereich wirkt");
        narrowed.Should().Contain("dossier_id = @");
        Occurrences(narrowed, "@").Should().BeGreaterThan(Occurrences(all, "@") + 3);
        Balanced(narrowed);
    }

    // ---- Weiches Löschen -------------------------------------------------------------------------

    /// <summary>
    /// Berichtigt F-Rm-13: Im Original ist das Löschen einer Amortisationszeile ohne Wirkung (die
    /// Prozedur wertet das Kennzeichen «D» nicht aus). Hier löscht das Repository weich.
    /// </summary>
    [Fact]
    public void Loeschen_einer_Amortisationszeile_wirkt_als_weiches_Loeschen()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("tester");
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(Now);
        var repository = new OrderPositionReportRepository(context, user, clock);
        var report = OrderPositionReport.Create(
            OrderPositionReportId.New(), OrderEntryId.New(), OrderTaskId.New(), OrderPositionId.New(), FeedbackTestData.SaleItem(), 2m, 3m);

        repository.Remove(report);

        report.IsDeleted.Should().BeTrue();
        report.DeletedAt.Should().Be(Now);
        report.DeletedBy.Should().Be("tester");
    }

    [Fact]
    public void Loeschen_einer_Rueckmeldung_loescht_ihre_Ist_Zeilen_mit()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(Now);
        var repository = new OrderTaskReportRepository(context, Substitute.For<ICurrentUser>(), clock);
        var report = FeedbackTestData.Report();
        report.ApplyResources(
            [
                FeedbackTestData.Row(OrderResourceKinds.Employee, FeedbackTestData.Anna, hours: 8m),
                FeedbackTestData.Row(OrderResourceKinds.Vehicle, FeedbackTestData.Truck, kilometres: 12m),
            ],
            FeedbackOrigins.Screen);

        repository.Remove(report);

        report.IsDeleted.Should().BeTrue();
        report.Resources.Should().OnlyContain(row => row.IsDeleted && row.DeletedBy == AuditingInterceptor.SystemUser);
    }

    /// <summary>
    /// RF-39: Eine beim Abgleich entfernte Ist-Zeile wird beim Speichern weich gelöscht, nicht aus der
    /// Tabelle entfernt: EF Core meldet die aus der Liste genommene Zeile als gelöscht, der
    /// <see cref="AuditingInterceptor"/> macht daraus eine Änderung mit Löschkennzeichen. Geprüft bis
    /// zur Liste der Zeilen, die EF Core schreiben würde; die Verbindung wird nicht geöffnet.
    /// </summary>
    [Fact]
    public void Eine_entfernte_Ist_Zeile_wird_beim_Speichern_weich_geloescht()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var report = FeedbackTestData.Report();
        var rows = report.ApplyResources(
            [
                FeedbackTestData.Row(OrderResourceKinds.Employee, FeedbackTestData.Anna, hours: 8m),
                FeedbackTestData.Row(OrderResourceKinds.Vehicle, FeedbackTestData.Truck, kilometres: 12m),
            ],
            FeedbackOrigins.Screen);
        var anna = rows[0];
        var truck = rows[1];
        context.Attach(report);
        context.Entry(anna).State.Should().Be(EntityState.Unchanged, "die Zeilen hängen an der Rückmeldung");

        var created = report.ApplyResources(
            [
                FeedbackTestData.Row(OrderResourceKinds.Employee, FeedbackTestData.Anna, hours: 9m, id: anna.Id),
                FeedbackTestData.Row(OrderResourceKinds.Employee, FeedbackTestData.Beat, hours: 4m),
            ],
            FeedbackOrigins.Screen);
        context.ChangeTracker.DetectChanges();

        context.Entry(truck).State.Should().Be(EntityState.Deleted);
        context.Entry(created.Single()).State.Should().Be(EntityState.Added);
        context.Entry(anna).State.Should().Be(EntityState.Modified);
        context.Entry(report).State.Should().Be(EntityState.Modified, "der Zähler Revision wechselt die Versionsmarke der Rückmeldung");

        Interceptor().SavingChanges(new DbContextEventData(null!, (_, _) => string.Empty, context), default);

#pragma warning disable EF1001 // Internes API von EF Core: nur hier, um ohne Datenbank zu sehen, was geschrieben würde.
        var toSave = context.GetService<IStateManager>().GetEntriesToSave(cascadeChanges: true);
#pragma warning restore EF1001

        var states = toSave.ToDictionary(entry => entry.ToEntityEntry().Entity, entry => entry.EntityState);
        states[truck].Should().Be(EntityState.Modified, "weiches Löschen ist eine Änderung, kein DELETE");
        states.Values.Should().NotContain(EntityState.Deleted);
        states.Should().HaveCount(4);
        truck.IsDeleted.Should().BeTrue();
        truck.DeletedAt.Should().Be(Now);
        truck.ReportId.Should().Be(report.Id, "die gelöschte Zeile behält ihre Rückmeldung");
        created.Single().TenantId.Should().Be(Tenant, "neue Zeilen erhalten den Mandanten");
        report.Resources.Should().NotContain(truck).And.HaveCount(2);
    }

    // ---- Hilfen ----------------------------------------------------------------------------------

    private static AuditingInterceptor Interceptor()
    {
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("tester");
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(Now);
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(true);
        tenant.CurrentTenant.Returns(new TenantId(Tenant));
        return new AuditingInterceptor(user, clock, tenant);
    }

    private static IModel DesignModel(OrderDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static (string? Schema, string? Table) Table<T>(IModel model) =>
        (Entity<T>(model).GetSchema(), Entity<T>(model).GetTableName());

    private static List<string> Columns<T>(IModel model) =>
        Entity<T>(model).GetProperties().Select(property => property.GetColumnName()).ToList();

    private static (int? Precision, int? Scale) Scale(IEntityType entity, string property) =>
        (entity.FindProperty(property)!.GetPrecision(), entity.FindProperty(property)!.GetScale());

    private static IIndex Index(IEntityType entity, params string[] properties) =>
        entity.GetIndexes().Single(index => index.Properties.Select(property => property.Name).SequenceEqual(properties));

    private static void LegacyIndex(IEntityType entity)
    {
        var index = Index(entity, "TenantId", "LegacyId");
        index.IsUnique.Should().BeTrue();
        index.GetFilter().Should().Be("legacy_id IS NOT NULL");
    }

    private static List<Type> Principals<T>(IModel model) =>
        Entity<T>(model).GetForeignKeys().Select(foreignKey => foreignKey.PrincipalEntityType.ClrType).ToList();

    private static void Registered<TService, TImplementation>(IServiceCollection services) =>
        services.Should().ContainSingle(
            descriptor => descriptor.ServiceType == typeof(TService)
                && descriptor.ImplementationType == typeof(TImplementation)
                && descriptor.Lifetime == ServiceLifetime.Scoped,
            typeof(TService).Name);

    private static int Occurrences(string text, string part) =>
        (text.Length - text.Replace(part, string.Empty, StringComparison.Ordinal).Length) / part.Length;

    /// <summary>Jede Klammer schliesst: die Anweisung ist vollständig (im Original F-Rm-09 nicht).</summary>
    private static void Balanced(string sql) =>
        Occurrences(sql, "(").Should().Be(Occurrences(sql, ")"));
}
