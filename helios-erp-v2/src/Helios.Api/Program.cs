using Helios.Modules.Warehouse.Infrastructure;
using Helios.Modules.Disposition.Infrastructure;
using Helios.Modules.Invoice.Infrastructure;
using Helios.Modules.Order.Infrastructure;
using Helios.Modules.Project.Infrastructure;
using Helios.Modules.Quotation.Infrastructure;
using Helios.Modules.Document.Infrastructure;
using Helios.Modules.Customer.Infrastructure;
using Helios.Modules.Tablet.Api;
using Helios.Modules.Tablet.Infrastructure;
using Helios.Api.Integration;
using Helios.Shared.Printing;
using Helios.Shared.Infrastructure.Mail;
using Helios.Api.Background;
using Helios.Api.Security;
using Helios.Modules.Address.Infrastructure;
using Helios.Modules.Employee.Infrastructure;
using Helios.Modules.Finance.Infrastructure;
using Helios.Modules.Item.Infrastructure;
using Helios.Modules.SystemAdmin.Api;
using Helios.Modules.SystemAdmin.Infrastructure;
using Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;
using Helios.Shared.Api;
using Helios.Shared.Application.Extensions;
using Helios.Shared.Infrastructure;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Serilog Configuration
builder.Host.UseSerilog((context, loggerConfig) =>
    loggerConfig.ReadFrom.Configuration(context.Configuration));

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHeliosApi();

// Anwendungsschicht: Handler, Validatoren und Pipeline aller Module.
builder.Services.AddSharedApplication(
    typeof(Helios.Modules.SystemAdmin.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Finance.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Item.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Address.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Employee.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Warehouse.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Disposition.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Invoice.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Order.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Project.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Quotation.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Document.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Customer.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Tablet.Application.AssemblyMarker).Assembly);

// Infrastruktur.
builder.Services.AddSharedInfrastructure();

// Mailversand: ohne eingetragenen Server wird nur festgehalten, dass gesendet würde (V-08).
builder.Services.AddHeliosMail(builder.Configuration);

var postgres = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Die Verbindungszeichenfolge 'ConnectionStrings:Postgres' fehlt.");
builder.Services.AddSystemAdminInfrastructure(postgres);
builder.Services.AddFinanceInfrastructure(postgres);
builder.Services.AddItemInfrastructure(postgres);
builder.Services.AddAddressInfrastructure(postgres);
builder.Services.AddEmployeeInfrastructure(postgres);
// Reihenfolge: Lager (hier) vor Auftrag (AddOrderInfrastructure). Die Befehlsklammer speichert die Kontexte in
// der Folge der Registrierung; die Lagerbuchung verlässt sich darauf (Register A-124, Test WarehouseSaveOrderTests).
builder.Services.AddWarehouseInfrastructure(postgres);
builder.Services.AddDispositionInfrastructure(postgres);
builder.Services.AddInvoiceInfrastructure(postgres);
builder.Services.AddOrderInfrastructure(postgres);
builder.Services.AddProjectInfrastructure(postgres);
builder.Services.AddQuotationInfrastructure(postgres);
builder.Services.AddDocumentInfrastructure(postgres);
builder.Services.AddCustomerInfrastructure(postgres);
builder.Services.AddTabletInfrastructure(postgres);
// Tablet «XOR Mobile» (Welle 8): Controller als Anwendungsteil.
builder.Services.AddTabletApi();

// Verbindungen zwischen den Modulen und Schalter des Rechenkerns; nach allen Add…Infrastructure (Regel M-6).
builder.Services.AddHeliosIntegration(builder.Configuration);

// PDF-Erzeugung für Vorschau und Druck (docs/druck/druckgrundlage.md).
builder.Services.AddHeliosPrinting(builder.Configuration["Helios:Printing:FontDirectory"]);

// Anmeldung und Sitzung: ohne gültige Sitzung ist kein Endpunkt erreichbar, ausser er
// erlaubt den anonymen Zugriff ausdrücklich (Anmeldung, Firmenliste).
builder.Services.AddSystemAdminApi(builder.Configuration);

// Kundenportal des WMS (V-P3): eigenes Anmeldeschema und Begrenzungen; nach AddSystemAdminApi (dort OnRejected 429).
builder.Services.AddWmsPortalApi(builder.Configuration);

// Hintergrunddienste je Mandant mit Systembenutzer (V-09); muss nach AddSystemAdminApi stehen.
builder.Services.AddHeliosBackground();
// Rechnung: Abgleich der Verweise auf Auftrag und Dossier nach Teilfehlern (Welle 7, R2).
builder.Services.AddHostedService<Helios.Modules.Invoice.Api.InvoiceReconcileHostedService>();

// Der Entwicklungszugang entsteht nur, wenn die Umgebung «Development» heisst UND er in der
// Konfiguration ausdrücklich eingeschaltet ist.
if (builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>($"{DevelopmentSeedOptions.SectionName}:Enabled"))
{
    builder.Services.Configure<DevelopmentSeedOptions>(
        builder.Configuration.GetSection(DevelopmentSeedOptions.SectionName));
    builder.Services.AddHostedService<DevelopmentSeeder>();
}

var app = builder.Build();

// Zuerst: Adresse und Protokoll des Aufrufers, wie sie ein vertrauter vorgeschalteter Server meldet.
app.UseForwardedHeaders();
// Portal-Host (V-P4): Anfragen über den Portal-Host erreichen nur /api/portal/** und /portal/**.
app.UseWmsPortalZone();
app.UseExceptionHandler();
app.UseSecurityHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseRequestHeaderCheck();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();

app.Run();
