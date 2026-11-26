# Shared Kernel — Helios ERP V2

Der Shared Kernel bündelt die Bausteine, die **alle** Module gemeinsam nutzen.
Er besteht aus zwei Projekten:

| Projekt | Abhängigkeiten | Zweck |
| --- | --- | --- |
| `Helios.Shared.Domain` | keine (reines C#) | Primitive, Value Objects, Guards, Domänen-Ausnahmen, Abstraktionen |
| `Helios.Shared.Application` | Domain, MediatR, FluentValidation, FluentResults, Mapster | CQRS-Verträge, Pipeline-Behaviors, Fehlermodell, Paginierung, CH-Validatoren |

> **Regel:** Die Domain-Schicht darf **niemals** eine Infrastruktur- oder
> Framework-Abhängigkeit erhalten. Deshalb ist `IDomainEvent` bewusst nicht von
> `MediatR.INotification` abgeleitet; die Brücke bildet
> `DomainEventNotification<T>` in der Application-Schicht.

---

## 1. Domain — Primitives

### `Entity<TId>`
Basis aller Entitäten. Identität über `Id` **und** konkreten Laufzeittyp.
Verwaltet die noch nicht publizierten Domain Events.

```csharp
public sealed class Vehicle : Entity<Guid>
{
    public Vehicle(Guid id, string plate) : base(id) => Plate = plate;

    private Vehicle() { } // EF Core

    public string Plate { get; private set; } = string.Empty;
}
```

### `AggregateRoot<TId>`
Marker für Aggregate-Wurzeln (nur diese dürfen über Repositories geladen
werden) und Träger des Concurrency-Tokens `Version` (→ PostgreSQL `xmin`).

### `AuditableEntity<TId>`
Standard-Basisklasse fachlicher Aggregate: mandantengebunden (`ITenantScoped`),
auditierbar (`IAuditable`) und mit Soft Delete (`ISoftDeletable`).
Die Methoden `SetCreated`, `SetModified`, `MarkDeleted`, `RestoreDeleted` und
`SetTenant` sind **ausschliesslich** für den EF-Core-Interceptor gedacht.

```csharp
public sealed class Customer : AuditableEntity<Guid>
{
    public Customer(Guid id, string name) : base(id) => Name = name;

    public string Name { get; private set; }

    public void Rename(string name)
    {
        Name = Guard.AgainstNullOrWhiteSpace(name);
        RaiseDomainEvent(new CustomerRenamed(Id, name));
    }
}
```

### `ValueObject`
Für Value Objects, die nicht als `record` ausdrückbar sind. Gleichheit über
`GetEqualityComponents()`.

```csharp
public sealed class Coordinate : ValueObject
{
    public Coordinate(decimal lat, decimal lon) { Latitude = lat; Longitude = lon; }

    public decimal Latitude { get; }
    public decimal Longitude { get; }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Latitude;
        yield return Longitude;
    }
}
```

### `IDomainEvent` / `DomainEvent`
Unveränderliche Ereignisse mit `EventId` und `OccurredOn`.

```csharp
public sealed record CustomerRenamed(Guid CustomerId, string NewName) : DomainEvent;
```

### Strongly Typed Ids
`IStronglyTypedId<TValue>` und `IGuidStronglyTypedId<TSelf>` definieren das
Protokoll (`New`, `From`, `Parse`, `TryParse`, `Empty`, `IsEmpty`).
Konkrete Beispiele: `TenantId`, `UserId`.

```csharp
var tenant = TenantId.New();
var user   = UserId.Parse("6f1c...");
if (UserId.TryParse(raw, out var parsed)) { /* ... */ }
```

Eigene Id für ein Modul:

```csharp
public readonly record struct OrderId(Guid Value) : IGuidStronglyTypedId<OrderId>
{
    public static OrderId Empty => new(Guid.Empty);
    public bool IsEmpty => Value == Guid.Empty;
    public static OrderId New() => new(Guid.NewGuid());
    public static OrderId From(Guid value) => new(value);
    public static OrderId Parse(string value) => new(Guid.Parse(value));
    public static bool TryParse(string? value, out OrderId result)
    {
        if (Guid.TryParse(value, out var g)) { result = new OrderId(g); return true; }
        result = Empty; return false;
    }
    public override string ToString() => Value.ToString();
}
```

---

## 2. Domain — Value Objects

| Typ | Zweck | Kurzbeispiel |
| --- | --- | --- |
| `Currency` | ISO 4217, unterstützt CHF/EUR/USD/GBP | `Currency.FromCode("chf")` |
| `Money` | Betrag + Währung, 2 Dezimalstellen (Banker's Rounding) | `Money.Chf(1234.5m)` → `CHF 1'234.50` |
| `DateRange` | Datumsintervall, **beide Grenzen inklusive** | `range.Overlaps(other)` |
| `DateTimeRange` | Zeitfenster, **halboffen** `[Start, End)` | Dispositionskonflikte |
| `Address` | Postalische Adresse (Value, nicht Entität) | `Address.Swiss("Bahnhofstrasse", "8001", "Zürich", "12")` |
| `CountryCode` | ISO 3166-1 Alpha-2 | `CountryCode.CH` |
| `LanguageCode` | Systemsprachen DE/FR/IT/EN | `LanguageCode.Fr.CultureName` → `fr-CH` |
| `EmailAddress` | Regex-validiert (`[GeneratedRegex]`), Domain lowercase | `EmailAddress.Create("Info@HELIOS.CH")` |
| `PhoneNumber` | E.164-Normalisierung, CH-Formatierung | `PhoneNumber.Create("044 123 45 67").Formatted` |
| `Weight` | Wert + `WeightUnit`, Basis kg | `Weight.FromTonnes(1.5m).Kilograms` → `1500` |
| `Volume` | Wert + `VolumeUnit`, Basis m³ | `Volume.FromLiters(1500m).CubicMeters` → `1.5` |
| `Dimensions` | L×B×H in Metern, berechnet `Volume` | `Dimensions.FromCentimeters(120, 60, 80)` |
| `Percentage` | 0–100, `ApplyTo(Money)` | `Percentage.SwissVatStandard.AddTo(netto)` |
| `Quantity` | Wert + Mengeneinheit | `Quantity.Hours(3m).MultiplyBy(Money.Chf(95m))` |

### Money — Rechnen und Runden

```csharp
var netto  = Money.Chf(1000m);
var mwst   = Percentage.SwissVatStandard.ApplyTo(netto); // CHF 81.00
var brutto = netto + mwst;                               // CHF 1'081.00
var bar    = brutto.RoundToNearestFiveRappen();          // 5-Rappen-Rundung

// Währungsmix ist ein Fehler:
// netto + Money.Of(10m, Currency.EUR) → CurrencyMismatchException
```

Reihenfolge der Rundung beachten: Bei der Erzeugung wird **immer** zuerst auf
zwei Dezimalstellen symmetrisch gerundet (`MidpointRounding.ToEven`);
`RoundToNearestFiveRappen()` arbeitet auf diesem Wert weiter.

### DateRange vs. DateTimeRange

```csharp
// Lagerperiode: 1.–31. Januar, beide Tage inklusive
var period = new DateRange(new DateOnly(2025, 1, 1), new DateOnly(2025, 1, 31));
period.DayCount;        // 31
period.WorkingDays();   // Mo–Fr im Zeitraum
period.Intersect(other); // DateRange? – null, wenn keine Überschneidung

// Disposition: aneinander anschliessende Einsätze kollidieren NICHT
var morning   = new DateTimeRange(start, start.AddHours(4));
var afternoon = new DateTimeRange(start.AddHours(4), start.AddHours(8));
morning.Overlaps(afternoon); // false
```

---

## 3. Domain — Guards

`Guard` prüft Invarianten in Konstruktoren und Fabriken und gibt den geprüften
Wert zurück. `[CallerArgumentExpression]` liefert aussagekräftige Meldungen.

```csharp
Guard.AgainstNull(customer);                       // ArgumentNullException
Guard.AgainstNullOrWhiteSpace(name);               // ArgumentException
Guard.AgainstNegative(amount);                     // ArgumentOutOfRangeException
Guard.AgainstNegativeOrZero(count);                // ArgumentOutOfRangeException
Guard.AgainstOutOfRange(page, 1, 100);             // ArgumentOutOfRangeException
Guard.AgainstInvalidLength(code, 3, 10);           // InvalidValueObjectException
Guard.AgainstInvalidFormat(plz, PlzPattern());     // InvalidValueObjectException
Guard.AgainstEmptyGuid(tenantId);                  // ArgumentException
Guard.Against(end < start, "Ende vor Beginn.");    // InvalidValueObjectException
```

---

## 4. Domain — Ausnahmen

Alle Ausnahmen erben von `DomainException` und tragen einen stabilen `Code`.

| Ausnahme | Code |
| --- | --- |
| `BusinessRuleViolationException` | `helios.domain.business_rule_violation` |
| `InvalidValueObjectException` | `helios.domain.invalid_value_object` |
| `CurrencyMismatchException` | `helios.domain.currency_mismatch` |
| `EntityNotFoundException` | `helios.domain.entity_not_found` |
| `ConcurrencyConflictException` | `helios.domain.concurrency_conflict` |

---

## 5. Domain — Abstraktionen

| Interface | Zweck |
| --- | --- |
| `IRepository<TEntity, TId>` | `GetByIdAsync`, `AddAsync`, `Update`, `Remove`, `ExistsAsync` |
| `IUnitOfWork` | `SaveChangesAsync` — wird vom `UnitOfWorkBehavior` aufgerufen |
| `IDateTimeProvider` | `UtcNow`, `Today`, `SwissTimeZone`, `NowInSwitzerland` (Testbarkeit) |
| `ICurrentUser` | `Id`, `UserName`, `TenantId`, `IsAuthenticated`, `HasPermission` |
| `ITenantContext` | `CurrentTenant`, `HasTenant`, `BeginScope(TenantId)` für Jobs |
| `ITranslatable` | `GetTranslation(LanguageCode)` für übersetzbare Stammdaten |

```csharp
public interface IOrderRepository : IRepository<Order, OrderId>
{
    Task<Order?> GetByNumberAsync(string number, CancellationToken ct = default);
}
```

---

## 6. Application — CQRS-Verträge

```csharp
// Command ohne Rückgabewert
public sealed record ArchiveOrder(OrderId Id) : ICommand;

// Command mit Rückgabewert
public sealed record CreateOrder(string CustomerNumber) : ICommand<OrderId>;

public sealed class CreateOrderHandler : ICommandHandler<CreateOrder, OrderId>
{
    public async Task<Result<OrderId>> Handle(CreateOrder command, CancellationToken ct)
    {
        // ... Domänenlogik
        return Result.Ok(OrderId.New());
    }
}

// Query
public sealed record GetOrder(OrderId Id) : IQuery<OrderDto>;

public sealed class GetOrderHandler : IQueryHandler<GetOrder, OrderDto>
{
    public async Task<Result<OrderDto>> Handle(GetOrder query, CancellationToken ct) => ...;
}
```

Cachefähige Query:

```csharp
public sealed record GetCountries(LanguageCode Language) : IQuery<IReadOnlyList<CountryDto>>, ICacheableQuery
{
    public string CacheKey => $"helios:countries:{Language}";
    public TimeSpan? Expiration => TimeSpan.FromHours(12);
}
```

Domain Events konsumieren:

```csharp
public sealed class CustomerRenamedHandler : IDomainEventHandler<CustomerRenamed>
{
    public Task Handle(DomainEventNotification<CustomerRenamed> notification, CancellationToken ct)
    {
        var @event = notification.DomainEvent;
        return Task.CompletedTask;
    }
}
```

Modulübergreifende Ereignisse (später via MassTransit):

```csharp
public sealed record OrderConfirmedIntegrationEvent(Guid OrderId, Guid Tenant)
    : IntegrationEvent(Tenant);
```

---

## 7. Application — Pipeline-Behaviors

Reihenfolge (per `AddSharedApplication` registriert):

```
Logging → Validation → Performance → Caching → UnitOfWork → Handler
```

| Behavior | Verhalten |
| --- | --- |
| `LoggingBehavior` | Request-Name, Dauer, Erfolg/Fehler, CorrelationId; Warnung > 500 ms |
| `ValidationBehavior` | Führt alle `IValidator<TRequest>` aus und gibt bei Fehlern `Result.Fail` mit `ValidationError` zurück — **keine** Exception |
| `PerformanceBehavior` | Warnung mit Benutzer-/Mandantenkontext bei > 3 s |
| `CachingBehavior` | Cache-Aside für `ICacheableQuery`; nur erfolgreiche Ergebnisse |
| `UnitOfWorkBehavior` | `SaveChangesAsync` nur für `ICommand` und nur bei Erfolg |

`ResultFactory.CreateFailedResult<TResponse>(errors)` erzeugt generisch das
passende `Result` bzw. `Result<T>` — dadurch funktionieren die Behaviors für
beide Varianten.

---

## 8. Application — Fehlermodell

Alle Fehler erben von `Error` (implementiert `FluentResults.IError`) und tragen
`Code`, `Message` und `Metadata`.

| Fehler | Standardcode |
| --- | --- |
| `ValidationError` | `helios.validation.failed` (+ `PropertyName`, `AttemptedValue`) |
| `NotFoundError` | `helios.resource.not_found` |
| `ConflictError` | `helios.resource.conflict` / `...already_exists` |
| `ForbiddenError` | `helios.security.forbidden` |
| `UnauthorizedError` | `helios.security.unauthorized` |
| `BusinessRuleError` | `helios.business_rule.violated` |

Codes sind ausschliesslich `ErrorCodes` zu entnehmen (Format
`helios.<bereich>.<fehler>`).

```csharp
if (order is null)
{
    return Result.Fail<OrderDto>(NotFoundError.For<Order>(query.Id));
}

if (!currentUser.HasPermission("orders.confirm"))
{
    return Result.Fail(ForbiddenError.MissingPermission("orders.confirm"));
}

return Result.Fail(BusinessRuleError.InvalidStateTransition("Draft", "Closed"));
```

---

## 9. Application — Paginierung

```csharp
public sealed record ListCustomers : PagedQuery, IQuery<PagedResult<CustomerDto>>;

// Aufruf: Page/PageSize werden automatisch begrenzt (1 … 200, Default 25)
var query = new ListCustomers { Page = 2, PageSize = 1000, SearchTerm = " Müller " };
query.PageSize;             // 200
query.Skip;                 // 200
query.NormalizedSearchTerm; // "Müller"

// Ergebnis
var page = PagedResult<CustomerDto>.Create(items, query.Page, query.PageSize, total);
page.TotalPages; page.HasNextPage; page.HasPreviousPage;
var dtos = page.Map(item => item.ToSummary());
```

---

## 10. Application — Infrastruktur-Abstraktionen

| Interface | Implementierung folgt in | Zweck |
| --- | --- | --- |
| `ICacheService` | Redis (Phase 0.4) | `GetAsync`, `SetAsync`, `RemoveAsync`, `RemoveByPrefixAsync`, `GetOrCreateAsync` |
| `IEventPublisher` | MassTransit/RabbitMQ | `PublishAsync`, `PublishAllAsync` |
| `ITranslationService` | PostgreSQL + Redis | `GetAsync(key, language)`, `GetManyAsync` |
| `IFileStorage` | MinIO/S3 | `UploadAsync`, `DownloadAsync`, `DeleteAsync`, `GetPresignedUrlAsync` |
| `INumberSequenceGenerator` | PostgreSQL-Sequenzen | `NextAsync("invoice")`, `NextBatchAsync` |

---

## 11. Application — Result-Erweiterungen

```csharp
using Helios.Shared.Application.Extensions;

var order = await repository.GetByIdAsync(id, ct);

return order.ToResult("Order", id)                       // null → NotFoundError
    .Ensure(order => order.IsEditable, new BusinessRuleError("Auftrag ist gesperrt."))
    .Tap(order => logger.LogInformation("Auftrag {Id} geladen.", order.Id))
    .Map(order => order.ToDto());

// Verzweigen ohne if/else:
var http = result.Match(
    value  => Results.Ok(value),
    errors => Results.BadRequest(errors));
```

Weitere Helfer: `Bind`, `BindAsync`, `TapError`, `FirstErrorCode`,
`FirstErrorMessage`.

---

## 12. Application — Schweizer Validatoren

`SwissFormats` enthält die Algorithmen, `SwissValidators` die
FluentValidation-Erweiterungen.

```csharp
public sealed class PaymentValidator : AbstractValidator<PaymentDto>
{
    public PaymentValidator()
    {
        RuleFor(p => p.Iban).MustBeValidIban();                     // CH/LI, Mod 97
        RuleFor(p => p.Uid).MustBeValidUid();                       // CHE-123.456.788
        RuleFor(p => p.Reference).MustBeValidEsrReference();        // 27 Stellen, Mod 10 rekursiv
        RuleFor(p => p.AhvNumber).MustBeValidAhvNumber();           // 756.xxxx.xxxx.xx
        RuleFor(p => p.PostalCode).MustBeValidSwissPostalCode();    // 1000–9999
    }
}

// Direkte Nutzung ohne Validator:
SwissFormats.IsValidIban("CH93 0076 2011 6238 5295 7");   // true
SwissFormats.FormatIban("CH9300762011623852957");         // "CH93 0076 2011 6238 5295 7"
SwissFormats.FormatAhvNumber("7569217076985");            // "756.9217.0769.85"
SwissFormats.ComputeEsrCheckDigit(payload26);             // Prüfziffer
```

---

## 13. Registrierung im Host

```csharp
builder.Services.AddSharedApplication(
    typeof(Helios.Modules.Order.Application.AssemblyMarker).Assembly,
    typeof(Helios.Modules.Finance.Application.AssemblyMarker).Assembly);
```

Registriert MediatR (Handler-Scan), alle Behaviors in korrekter Reihenfolge,
alle FluentValidation-Validatoren und die Mapster-Konfiguration
(`TypeAdapterConfig` als Singleton, `IMapper` als Scoped).

---

## 14. Konventionen für Modul-Entwickler

1. Fachliche Aggregate erben von `AuditableEntity<TId>` mit einer Strongly Typed Id.
2. Invarianten werden im Konstruktor bzw. in statischen Fabriken mit `Guard` geprüft.
3. Zustandsänderungen erfolgen über Methoden, nie über öffentliche Setter.
4. Erwartbare Fehler → `Result.Fail(...)` mit einem Fehler aus `Errors`;
   Ausnahmen nur für Programmier- oder Infrastrukturfehler.
5. Geldbeträge ausschliesslich als `Money`, niemals als `decimal`.
6. Zeiträume als `DateRange`/`DateTimeRange` — insbesondere für Überschneidungsprüfungen.
7. Fehlercodes ausschliesslich aus `ErrorCodes`.
8. Alle asynchronen Methoden erhalten ein `CancellationToken`.

---

## 15. Teststatus

`tests/Helios.Shared.Tests` — **415 Tests, alle grün** (xUnit + FluentAssertions):
`MoneyTests`, `CurrencyTests`, `DateRangeTests`, `DateTimeRangeTests`,
`EmailAddressTests`, `PhoneNumberTests`, `AddressTests`, `WeightTests`,
`VolumeTests`, `DimensionsTests`, `PercentageTests`, `QuantityTests`,
`CountryCodeTests`, `LanguageCodeTests`, `EntityTests`, `ValueObjectTests`,
`StronglyTypedIdTests`, `GuardTests`, `DomainExceptionTests`, `ErrorTests`,
`ResultFactoryTests`, `ResultExtensionsTests`, `PagedResultTests`,
`PagedQueryTests`, `ValidationBehaviorTests`, `UnitOfWorkBehaviorTests`,
`LoggingAndPerformanceBehaviorTests`, `DomainEventNotificationTests`,
`DependencyInjectionTests`, `SwissValidatorsTests`.

Ausführen:

```powershell
dotnet build helios-erp-v2/Helios.sln
dotnet test helios-erp-v2/tests/Helios.Shared.Tests/
```

---

## 16. Noch nicht Teil des Shared Kernels

Folgt in Phase 0.4/0.5 in `Helios.Shared.Infrastructure`:
DbContext-Basis und EF-Core-Konfiguration, Value-Object-Converter,
Audit-/Tenant-/Domain-Event-Interceptoren, Redis-`ICacheService`,
MinIO-`IFileStorage`, `IDateTimeProvider`- und `ICurrentUser`-Implementierungen,
Multi-Tenancy-Middleware sowie Auth/JWT.