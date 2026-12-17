using System.IO.Pipelines;
using System.Net;
using FluentResults;
using FluentValidation;
using Helios.Api.Background;
using Helios.Api.Integration.Warehouse.Wms.Portal;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.SystemAdmin.Api;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Api;
using Helios.Shared.Application.Behaviors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Portal;

/// <summary>
/// Die Controller des Kundenportals über HTTP, im Speicher und ohne Datenbank (Abgleich T4, «Controller-Tests»): dieselbe
/// Pipeline wie <c>Program.cs</c> (Weiterleitung, Portal-Zone, Fehlerbehandlung, Kopfzeilen, Anmeldung, Begrenzung,
/// Rechte, Controller), dieselben Registrierungen für Anmeldung, Portal-Schema und Systembenutzer, die echten Handler,
/// Prüfungen und Pipeline-Schritte des Lagermoduls, dazu der Adapter der Länder und die Länderabfrage des Moduls Adresse.
/// Ersetzt sind nur die Speicher und Teil 1 (Ports als Attrappen); dazu kommen anonyme Platzhalter für einige Pfade
/// ausserhalb des Portals (<see cref="OutsidePlaceholderPaths"/>), damit die Tests der Portal-Zone ein echtes Ziel haben.
/// Der Server im Speicher verhält sich bei der Grösse des Anfragekörpers wie Kestrel: Vorgabe 30 MB, über der Grenze
/// <see cref="BadHttpRequestException"/> mit 413 beim ersten Lesen.
/// </summary>
internal sealed class PortalHttpHost : IAsyncDisposable
{
    public const string PortalHost = "portal.example.test";

    public const string InternalHost = "helios.intern.test";

    /// <summary>Antwort der Platzhalter ausserhalb des Portals.</summary>
    public const string PlaceholderText = "Platzhalter ausserhalb des Portals";

    /// <summary>Erfundenes Sitzungs-Token des Portals.</summary>
    public const string SessionToken = "portal-sitzung-erfunden-0001";

    public const int ClientNumber = 4711;

    public static readonly Guid TenantId = Guid.Parse("0190c000-0000-7000-8000-0000000000a1");
    public static readonly Guid ClientId = Guid.Parse("0190c000-0000-7000-8000-0000000000c1");
    public static readonly Guid SwitzerlandId = Guid.Parse("0190c000-0000-7000-8000-0000000000d1");
    public static readonly Guid GermanyId = Guid.Parse("0190c000-0000-7000-8000-0000000000d2");
    public static readonly PortalAccountId AccountId = new(Guid.Parse("0190c000-0000-7000-8000-0000000000b1"));
    public static readonly PortalSessionId SessionId = new(Guid.Parse("0190c000-0000-7000-8000-0000000000b2"));

    /// <summary>Pfade ausserhalb des Portals mit Platzhalter (anonym, 200): Startseite, Swagger, interne Anmeldung, «portalx».</summary>
    public static readonly IReadOnlyList<string> OutsidePlaceholderPaths =
        ["/", "/swagger/index.html", "/api/v1/auth/session", "/portalx", "/api/portalx/v1/countries"];

    private const string PortalControllerNamespace = "Helios.Modules.Warehouse.Api.Wms.Portal";

    private readonly WebApplication _app;
    private readonly InMemoryServer _server = new();
    private readonly List<HttpClient> _clients = [];

    private PortalHttpHost(PortalSettings settings)
    {
        Settings = settings;
        Sessions.AuthenticateAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns((PortalPrincipal?)null);

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production,
            ApplicationName = typeof(PortalHttpHost).Assembly.GetName().Name,
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PortalSettings.SectionName + ":" + nameof(PortalSettings.PublicHost)] = PortalHost,
        });
        var services = builder.Services;
        services.AddLogging();
        services.AddSingleton<IServer>(_server);

        // Wie Program.cs, beschränkt auf die Controller des Portals (Bereich «Wms», Ordner «Portal»).
        services.AddControllers().ConfigureApplicationPartManager(manager =>
        {
            manager.ApplicationParts.Clear();
            manager.ApplicationParts.Add(new AssemblyPart(typeof(PortalAuthController).Assembly));
            manager.FeatureProviders.Add(new PortalControllersOnly());
        });
        services.AddHeliosApi();
        services.AddPortalMediator();
        services.AddSharedInfrastructure();
        services.AddSystemAdminApi(builder.Configuration);
        services.AddWmsPortalApi(builder.Configuration);
        services.AddHeliosBackground();

        // Portal (wie WmsPortalRegistration und WmsPortalAccountsRegistration), Speicher und Teil 1 als Attrappen.
        services.AddSingleton(settings);
        services.TryAddScoped<IPortalRequestContext, PortalRequestContext>();
        services.TryAddScoped<IPortalAccessGuard, PortalAccessGuard>();
        services.AddSingleton(Sessions);
        services.AddSingleton(Intake);
        services.AddSingleton(Orders);
        services.AddSingleton(Replays);
        services.AddSingleton(Notifications);
        services.AddSingleton(Events);
        services.AddSingleton(Addresses);
        services.AddSingleton(AddressReads);
        services.AddSingleton(Items);
        services.AddSingleton(Catalog);
        services.AddSingleton(UnitOfWork);
        services.AddSingleton(Substitute.For<IIdentityStore>());
        services.AddSingleton(Observed);

        // Länder: Adapter des Hosts (P-WP3) und die echte Abfrage des Moduls Adresse; nur der Speicher ist ersetzt.
        services.AddWarehouseWmsPortalIntegration();
        services.AddTransient<IRequestHandler<ListCountryOptions, Result<IReadOnlyList<CountryOptionDto>>>, ListCountryOptionsHandler>();
        services.AddScoped<ICountryRepository, RecordingCountryRepository>();

        _app = builder.Build();
        _app.UseForwardedHeaders();
        _app.UseWmsPortalZone();
        _app.UseExceptionHandler();
        _app.UseSecurityHeaders();
        _app.UseRequestHeaderCheck();
        _app.UseAuthentication();
        _app.UseRateLimiter();
        _app.UseAuthorization();
        _app.MapControllers();

        // Platzhalter für Pfade ausserhalb des Portals, die der Host sonst nicht kennt: über den internen Host 200, über den
        // Portal-Host 404 nur wegen der Portal-Zone (nicht, weil es den Pfad nicht gibt).
        foreach (var path in OutsidePlaceholderPaths)
        {
            _app.MapGet(path, () => PlaceholderText).AllowAnonymous();
        }
    }

    public PortalSettings Settings { get; }

    public IPortalSessionAuthenticator Sessions { get; } = Substitute.For<IPortalSessionAuthenticator>();

    public IWmsPortalOrderIntake Intake { get; } = Substitute.For<IWmsPortalOrderIntake>();

    public IWmsPortalOrderDirectory Orders { get; } = Substitute.For<IWmsPortalOrderDirectory>();

    public IPortalOrderReplays Replays { get; } = Substitute.For<IPortalOrderReplays>();

    public IPortalNotificationRepository Notifications { get; } = Substitute.For<IPortalNotificationRepository>();

    public IPortalEventLog Events { get; } = Substitute.For<IPortalEventLog>();

    public IPortalAddressRepository Addresses { get; } = Substitute.For<IPortalAddressRepository>();

    public IPortalAddressReadStore AddressReads { get; } = Substitute.For<IPortalAddressReadStore>();

    public IWmsItemReadStore Items { get; } = Substitute.For<IWmsItemReadStore>();

    public IWmsItemCatalog Catalog { get; } = Substitute.For<IWmsItemCatalog>();

    public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();

    /// <summary>Was die Länderabfrage des Moduls Adresse über Mandant und Benutzer der Anfrage gesehen hat.</summary>
    public ObservedRequestUser Observed { get; } = new();

    /// <summary>Startet den Host; <paramref name="configure"/> ändert die Einstellungen des Portals.</summary>
    public static async Task<PortalHttpHost> StartAsync(Action<PortalSettings>? configure = null)
    {
        var settings = new PortalSettings { MaxUploadMegabytes = 1, MaxRequestMegabytes = 2, ModulePermissions = ["warehouse.wms.orders.view"] };
        configure?.Invoke(settings);
        var host = new PortalHttpHost(settings);
        await host._app.StartAsync();
        return host;
    }

    /// <summary>Konto mit den genannten Funktionen; gilt für das Token <see cref="SessionToken"/>.</summary>
    public static PortalPrincipal Principal(params string[] functions) => new(
        AccountId,
        TenantId,
        ClientId,
        ClientNumber,
        new PortalRoleId(Guid.Parse("0190c000-0000-7000-8000-0000000000aa")),
        "kunde@example.ch",
        "de",
        SessionId,
        new HashSet<string>(functions, StringComparer.Ordinal),
        IsMainAccount: false);

    /// <summary>Meldet das Konto mit den Funktionen an (Portal-Cookie mit <see cref="SessionToken"/>).</summary>
    public PortalPrincipal SignIn(params string[] functions)
    {
        var principal = Principal(functions);
        Sessions.AuthenticateAsync(SessionToken, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(principal);
        return principal;
    }

    /// <summary>
    /// Ein Client über <paramref name="host"/> mit der Kopfzeile <c>X-Helios-Request</c> und, falls verlangt, dem Portal-Cookie
    /// (Name ausserhalb der Entwicklung: <see cref="PortalAuthentication.CookieName"/>).
    /// </summary>
    public HttpClient Client(string host = PortalHost, bool withCookie = true)
    {
        var client = new HttpClient(new InMemoryHandler(_server)) { BaseAddress = new Uri("https://" + host + "/") };
        client.DefaultRequestHeaders.TryAddWithoutValidation(SystemAdminApi.RequestHeader, "1");
        if (withCookie)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", PortalAuthentication.CookieName + "=" + SessionToken);
        }

        _clients.Add(client);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    /// <summary>Nur die Controller des Portals (Namensraum <c>…Api.Wms.Portal</c>), damit keine fremde Route mitläuft.</summary>
    private sealed class PortalControllersOnly : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            var others = feature.Controllers
                .Where(controller => !(controller.Namespace ?? string.Empty).StartsWith(PortalControllerNamespace, StringComparison.Ordinal))
                .ToList();
            foreach (var controller in others)
            {
                feature.Controllers.Remove(controller);
            }
        }
    }
}

/// <summary>Was ein Modul in der Anfrage über Mandant und Benutzer sieht (V-P2).</summary>
internal sealed class ObservedRequestUser
{
    private readonly object _gate = new();

    public int Calls { get; private set; }

    public Guid? TenantId { get; private set; }

    public string? UserName { get; private set; }

    public Guid? UserId { get; private set; }

    public bool IsAuthenticated { get; private set; }

    public IReadOnlyCollection<string> Permissions { get; private set; } = [];

    public bool IsAdministrator { get; private set; }

    public void Record(ITenantContext tenant, ICurrentUser user)
    {
        lock (_gate)
        {
            Calls++;
            TenantId = tenant.HasTenant ? tenant.CurrentTenant.Value : null;
            UserName = user.UserName;
            UserId = user.Id?.Value;
            IsAuthenticated = user.IsAuthenticated;
            Permissions = [.. user.Permissions];
            IsAdministrator = user.HasPermission("system.administrator");
        }
    }
}

/// <summary>Länder des Mandanten im Speicher; hält fest, welchen Mandanten und Benutzer die Abfrage sieht.</summary>
internal sealed class RecordingCountryRepository(ITenantContext tenant, ICurrentUser user, ObservedRequestUser observed) : ICountryRepository
{
    private static readonly IReadOnlyList<Country> Countries =
    [
        Country.Create(new CountryId(PortalHttpHost.SwitzerlandId), "Schweiz", "CH", "CHE", isoNumeric: 756, legacyId: 756),
        Country.Create(new CountryId(PortalHttpHost.GermanyId), "Deutschland", "DE", "DEU", isoNumeric: 276, legacyId: 276),
    ];

    public Task<IReadOnlyList<Country>> ListAsync(CancellationToken cancellationToken = default)
    {
        observed.Record(tenant, user);
        return Task.FromResult(Countries);
    }

    public Task<IReadOnlyList<Country>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default) => ListAsync(cancellationToken);

    public Task<Country?> FindIncludingDeletedAsync(CountryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Countries.FirstOrDefault(country => country.Id == id));
}

/// <summary>Mediator, Pipeline-Schritte und Prüfungen wie <c>AddSharedApplication</c>, beschränkt auf das Lagermodul.</summary>
internal static class PortalMediator
{
    public static IServiceCollection AddPortalMediator(this IServiceCollection services)
    {
        var warehouse = typeof(Helios.Modules.Warehouse.Application.AssemblyMarker).Assembly;
        services.AddMediatR(configuration => configuration.RegisterServicesFromAssembly(warehouse));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(PerformanceBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(CachingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(UnitOfWorkBehavior<,>));
        services.AddValidatorsFromAssembly(warehouse, includeInternalTypes: true);
        return services;
    }
}

/// <summary>
/// Server im Speicher (an Stelle von Kestrel, ohne Netz): baut aus einer <see cref="HttpRequestMessage"/> die Merkmale einer
/// Anfrage, lässt die Anwendung laufen und gibt die Antwort zurück. Wie Kestrel: Vorgabe für den Anfragekörper 30 MB, über
/// der Grenze <see cref="BadHttpRequestException"/> mit 413 beim ersten Lesen; ein Fehler vor Beginn der Antwort ergibt 500
/// bzw. den Status der <see cref="BadHttpRequestException"/>, ohne Körper.
/// </summary>
internal sealed class InMemoryServer : IServer
{
    /// <summary>Vorgabe von Kestrel (<c>KestrelServerLimits.MaxRequestBodySize</c>).</summary>
    public const long DefaultMaxRequestBodySize = 30_000_000;

    private IRequestRunner? _runner;

    public IFeatureCollection Features { get; } = new FeatureCollection();

    public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
        where TContext : notnull
    {
        _runner = new RequestRunner<TContext>(application);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void Dispose()
    {
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var runner = _runner ?? throw new InvalidOperationException("Der Server ist nicht gestartet.");
        var uri = request.RequestUri ?? throw new InvalidOperationException("Die Anfrage nennt keine Adresse.");
        var content = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);

        var headers = new HeaderDictionary { [Microsoft.Net.Http.Headers.HeaderNames.Host] = request.Headers.Host ?? uri.Authority };
        foreach (var header in request.Headers.Where(header => header.Key != Microsoft.Net.Http.Headers.HeaderNames.Host))
        {
            headers.Append(header.Key, header.Value.ToArray());
        }

        if (request.Content is not null)
        {
            foreach (var header in request.Content.Headers)
            {
                headers[header.Key] = header.Value.ToArray();
            }

            if (request.Headers.TransferEncodingChunked == true)
            {
                // Ohne Längenangabe wie ein Browser, der den Körper streamt: die Grenze greift erst beim Lesen.
                headers.ContentLength = null;
            }
            else
            {
                headers.ContentLength = content.LongLength;
            }
        }

        var limit = new MaxRequestBodySizeFeature();
        var lengthKnown = headers.ContentLength is not null || request.Content is null;
        var features = new FeatureCollection();
        features.Set<IHttpRequestFeature>(new HttpRequestFeature
        {
            Protocol = "HTTP/1.1",
            Method = request.Method.Method,
            Scheme = uri.Scheme,
            PathBase = string.Empty,
            Path = PathString.FromUriComponent(uri).Value ?? "/",
            QueryString = uri.Query,
            RawTarget = uri.PathAndQuery,
            Headers = headers,
            Body = new RequestBodyStream(content, limit, lengthKnown),
        });
        var response = new ResponseFeature();
        features.Set<IHttpResponseFeature>(response);
        features.Set<IHttpResponseBodyFeature>(response);
        features.Set<IHttpMaxRequestBodySizeFeature>(limit);
        features.Set<IHttpRequestBodyDetectionFeature>(new BodyDetectionFeature(content.Length > 0));
        features.Set<IHttpConnectionFeature>(new HttpConnectionFeature
        {
            ConnectionId = Guid.NewGuid().ToString("N"),
            RemoteIpAddress = IPAddress.Loopback,
            LocalIpAddress = IPAddress.Loopback,
            RemotePort = 50_000,
            LocalPort = 443,
        });
        features.Set<IHttpRequestLifetimeFeature>(new HttpRequestLifetimeFeature { RequestAborted = cancellationToken });

        await runner.RunAsync(features, response);

        var message = new HttpResponseMessage((HttpStatusCode)response.StatusCode)
        {
            RequestMessage = request,
            Content = new ByteArrayContent(response.Content.ToArray()),
        };
        foreach (var header in response.Headers)
        {
            var values = header.Value.Select(value => value ?? string.Empty).ToArray();
            if (!message.Headers.TryAddWithoutValidation(header.Key, values))
            {
                message.Content.Headers.TryAddWithoutValidation(header.Key, values);
            }
        }

        return message;
    }

    private interface IRequestRunner
    {
        Task RunAsync(IFeatureCollection features, ResponseFeature response);
    }

    private sealed class RequestRunner<TContext>(IHttpApplication<TContext> application) : IRequestRunner
        where TContext : notnull
    {
        public async Task RunAsync(IFeatureCollection features, ResponseFeature response)
        {
            var context = application.CreateContext(features);
            Exception? failure = null;
            try
            {
                await application.ProcessRequestAsync(context);
            }
            catch (Exception exception) when (!response.HasStarted)
            {
                failure = exception;
                response.Reject(exception);
            }

            await response.CompleteAsync();
            await response.FireCompletedAsync();
            application.DisposeContext(context, failure);
        }
    }

    /// <summary>Grenze des Anfragekörpers wie Kestrel: nach dem ersten Lesen nicht mehr änderbar.</summary>
    private sealed class MaxRequestBodySizeFeature : IHttpMaxRequestBodySizeFeature
    {
        private long? _maxRequestBodySize = DefaultMaxRequestBodySize;

        public bool IsReadOnly { get; set; }

        public long? MaxRequestBodySize
        {
            get => _maxRequestBodySize;
            set
            {
                if (IsReadOnly)
                {
                    throw new InvalidOperationException("Der Anfragekörper wird schon gelesen.");
                }

                _maxRequestBodySize = value;
            }
        }
    }

    private sealed class BodyDetectionFeature(bool canHaveBody) : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody { get; } = canHaveBody;
    }

    /// <summary>
    /// Anfragekörper mit Grenze wie Kestrel: mit <c>Content-Length</c> beim ersten Lesen geprüft, ohne (chunked) sobald die
    /// gelesenen Bytes die Grenze überschreiten.
    /// </summary>
    private sealed class RequestBodyStream(byte[] content, MaxRequestBodySizeFeature limit, bool lengthKnown) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            limit.IsReadOnly = true;
            var count = Math.Min(buffer.Length, content.Length - _position);
            if (limit.MaxRequestBodySize is { } max && (lengthKnown ? content.LongLength : (long)_position + count) > max)
            {
                throw new BadHttpRequestException(
                    $"Request body too large. The max request body size is {max} bytes.",
                    StatusCodes.Status413PayloadTooLarge);
            }

            content.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromResult(Read(buffer.AsSpan(offset, count)));

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Read(buffer.Span));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Antwort im Speicher; begonnen mit dem ersten Schreiben oder Leeren (wie Kestrel).</summary>
    private sealed class ResponseFeature : HttpResponseFeature, IHttpResponseBodyFeature
    {
        private readonly Stack<(Func<object, Task> Callback, object State)> _onStarting = new();
        private readonly Stack<(Func<object, Task> Callback, object State)> _onCompleted = new();
        private PipeWriter? _writer;
        private bool _started;

        public ResponseFeature() => Stream = new StartingStream(this);

        public MemoryStream Content { get; } = new();

        public override bool HasStarted => _started;

        public Stream Stream { get; }

        public PipeWriter Writer => _writer ??= PipeWriter.Create(Stream, new StreamPipeWriterOptions(leaveOpen: true));

        public override void OnStarting(Func<object, Task> callback, object state)
        {
            if (_started)
            {
                throw new InvalidOperationException("Die Antwort hat schon begonnen.");
            }

            _onStarting.Push((callback, state));
        }

        public override void OnCompleted(Func<object, Task> callback, object state) => _onCompleted.Push((callback, state));

        public void DisableBuffering()
        {
        }

        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (_started)
            {
                return;
            }

            while (_onStarting.TryPop(out var entry))
            {
                await entry.Callback(entry.State);
            }

            _started = true;
        }

        public Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken = default) =>
            SendFileFallback.SendFileAsync(Stream, path, offset, count, cancellationToken);

        public async Task CompleteAsync()
        {
            if (_writer is not null)
            {
                await _writer.FlushAsync();
            }

            await StartAsync();
        }

        public async Task FireCompletedAsync()
        {
            while (_onCompleted.TryPop(out var entry))
            {
                await entry.Callback(entry.State);
            }
        }

        /// <summary>Wie Kestrel nach einem Fehler der Anwendung vor Beginn der Antwort.</summary>
        public void Reject(Exception exception)
        {
            StatusCode = exception is BadHttpRequestException rejected ? rejected.StatusCode : StatusCodes.Status500InternalServerError;
            ReasonPhrase = null;
            Headers.Clear();
            Content.SetLength(0);
        }

        private sealed class StartingStream(ResponseFeature owner) : Stream
        {
            public override bool CanRead => false;

            public override bool CanSeek => false;

            public override bool CanWrite => true;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush() => owner.StartAsync().GetAwaiter().GetResult();

            public override Task FlushAsync(CancellationToken cancellationToken) => owner.StartAsync(cancellationToken);

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count)
            {
                owner.StartAsync().GetAwaiter().GetResult();
                owner.Content.Write(buffer, offset, count);
            }

            public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                await owner.StartAsync(cancellationToken);
                await owner.Content.WriteAsync(buffer.AsMemory(offset, count), cancellationToken);
            }

            public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                await owner.StartAsync(cancellationToken);
                await owner.Content.WriteAsync(buffer, cancellationToken);
            }
        }
    }
}

/// <summary>Leitet die Anfragen eines <see cref="HttpClient"/> an den <see cref="InMemoryServer"/>.</summary>
internal sealed class InMemoryHandler(InMemoryServer server) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        server.SendAsync(request, cancellationToken);
}
