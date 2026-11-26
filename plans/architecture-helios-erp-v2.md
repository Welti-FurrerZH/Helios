# Helios ERP V2 — Architektur-Dokumentation

**Version:** 1.0  
**Datum:** 22. Juli 2026  
**Autor:** Architektur-Team  
**Status:** Entwurf zur Freigabe  

---

## Inhaltsverzeichnis

1. [Executive Summary](#1-executive-summary)
2. [Tech-Stack Entscheidungen](#2-tech-stack-entscheidungen)
3. [System-Architektur](#3-system-architektur)
4. [Domain-Modell — DDD Bounded Contexts](#4-domain-modell--ddd-bounded-contexts)
5. [Datenbank-Design](#5-datenbank-design)
6. [API-Design](#6-api-design)
7. [Frontend-Architektur](#7-frontend-architektur)
8. [Authentifizierung und Autorisierung](#8-authentifizierung-und-autorisierung)
9. [Mehrsprachigkeits-Strategie](#9-mehrsprachigkeits-strategie)
10. [Integrations-Architektur](#10-integrations-architektur)
11. [Infrastruktur und Deployment](#11-infrastruktur-und-deployment)
12. [Modul-Übersicht](#12-modul-übersicht)
13. [Datenmigrations-Strategie](#13-datenmigrations-strategie)
14. [Phasenplan](#14-phasenplan)
15. [Risiken und Mitigationen](#15-risiken-und-mitigationen)
16. [Glossar](#16-glossar)

---

## 1. Executive Summary

### 1.1 Ausgangslage

Das bestehende Helios ERP ist ein branchenspezifisches System für die Umzugs-, Kunsttransport- und Lagerlogistik-Branche in der Schweiz. Es basiert auf einer **SQL Server-Datenbank** mit **692 Stored Procedures** als primäre Business-Logik-Schicht — ein klassisches Fat-Database-Pattern ohne Foreign Keys und mit proprietärem Mehrsprachigkeitssystem.

**Kennzahlen des Altsystems:**

| Metrik | Wert |
|--------|------|
| Tabellen | 197 |
| Spalten gesamt | 3543 |
| Datensätze | 39 Mio. |
| Datenbankgrösse | ~17 GB |
| Stored Procedures | 692 |
| Functions | 43 |
| Triggers | 18 |
| Foreign Keys | 0 |
| Übersetzungseinträge | 9.3 Mio. |
| Sprachen | 4 (DE, FR, IT, EN) |

### 1.2 Ziel

Ein **1:1 funktionaler Nachbau** mit modernstem Tech-Stack, der:

- Alle bestehenden Geschäftsprozesse vollständig abbildet
- Cloud-native, horizontal skalierbar und wartbar ist
- Domain-Driven Design und Clean Architecture implementiert
- Eine vollständige API-first-Strategie verfolgt
- Datenmigration vom Altsystem ermöglicht

### 1.3 Architektur-Entscheidung: Modular Monolith

Wir empfehlen einen **Modular Monolith** als Architekturstil — nicht Microservices.

| Kriterium | Modular Monolith | Microservices |
|-----------|-----------------|---------------|
| Komplexität | Geringer | Deutlich höher |
| Team-Grösse | Passt zu kleinem Team | Erfordert mehrere Teams |
| Datenkonsistenz | Einfacher mit einer DB | Distributed Transactions nötig |
| Deployment | Einfacher | Kubernetes-Orchestrierung nötig |
| Refactoring zu MS | Jederzeit möglich | — |
| Time-to-Market | Schneller | Langsamer |

> **Entscheidung:** Modular Monolith mit klaren Modul-Grenzen, die bei Bedarf zu Microservices extrahiert werden können.

---

## 2. Tech-Stack Entscheidungen

### 2.1 Übersicht

| Schicht | Technologie | Version |
|---------|-------------|---------|
| **Backend** | .NET 9 / ASP.NET Core / C# 13 | LTS |
| **Frontend** | React 19 + TypeScript 5.x | Latest |
| **Datenbank** | PostgreSQL 17 | LTS |
| **ORM** | Entity Framework Core 9 | Latest |
| **Cache** | Redis 8 | Latest |
| **Dokumentenspeicher** | MinIO (S3-kompatibel) | Latest |
| **Message Bus** | MassTransit (InMemory / RabbitMQ) | 8.x |
| **CI/CD** | GitHub Actions | — |
| **Container** | Docker + Kubernetes | — |
| **Monitoring** | OpenTelemetry + Grafana + Loki | — |

### 2.2 Backend: .NET 9 / ASP.NET Core

**Begründung:**

- **Enterprise-tauglich:** Bewährt für komplexe ERP-Systeme
- **Performance:** Einer der schnellsten Web-Frameworks laut TechEmpower Benchmarks
- **Typsicherheit:** C# bietet starke Typisierung, ideal für komplexe Domänenlogik
- **Ökosystem:** Entity Framework Core, MediatR, FluentValidation, Hangfire
- **Schweizer Markt:** Hohe Verbreitung in der Schweizer Enterprise-Landschaft
- **Long-Term Support:** Microsoft garantiert langfristigen Support

**Kern-Libraries:**

| Library | Zweck | Version |
|---------|-------|---------|
| MediatR | CQRS Pattern, Command/Query-Trennung | 12.x |
| FluentValidation | Eingabevalidierung | 11.x |
| Mapster | Object Mapping, schneller als AutoMapper | 7.x |
| Entity Framework Core | ORM + Migrations | 9.x |
| Hangfire | Background Jobs, Scheduling | 1.8.x |
| Serilog | Strukturiertes Logging | 4.x |
| Polly | Resilience, Retry-Policies | 8.x |
| MassTransit | Message Bus intern | 8.x |
| FluentResults | Result Pattern | 3.x |
| QuestPDF | PDF-Generierung serverseitig | 2024.x |

### 2.3 Frontend: React 19 + TypeScript

**Begründung:**

- **Grösstes Ökosystem:** Maximale Verfügbarkeit von Entwicklern und Libraries
- **TanStack:** Router, Query, Table — perfekt für datenintensive ERP-UIs
- **Shadcn/UI:** Hochwertige, anpassbare Komponenten ohne Vendor-Lock-in
- **TypeScript:** End-to-End Typsicherheit mit dem Backend

**Kern-Libraries:**

| Library | Zweck |
|---------|-------|
| TanStack Router | Type-safe Routing |
| TanStack Query | Server State Management, Caching |
| TanStack Table | Komplexe Datentabellen mit Sortierung und Filter |
| Zustand | Client State Management |
| Shadcn/UI + Radix | UI-Komponenten |
| Tailwind CSS 4 | Utility-first CSS |
| React Hook Form + Zod | Formulare + Validierung |
| i18next | Internationalisierung |
| dnd-kit | Drag and Drop für Disposition |
| Recharts | Diagramme und Charts |

### 2.4 Datenbank: PostgreSQL 17

**Begründung:**

- **Open Source:** Keine Lizenzkosten im Vergleich zu SQL Server
- **JSON-Support:** JSONB für flexible Datenstrukturen
- **Partitioning:** Native Table Partitioning für grosse Journal-Tabellen
- **Full-Text Search:** Integrierte Volltextsuche
- **Row-Level Security:** Native Multi-Tenancy-Unterstützung
- **Extensions:** PostGIS für Geo, pg_trgm für Fuzzy Search
- **Schweizer Hosting:** Verfügbar bei allen Schweizer Cloud-Anbietern

### 2.5 Caching: Redis 8

- Session-Management
- Übersetzungs-Cache (9.3 Mio. Einträge als In-Memory)
- Stammdaten-Cache
- Rate Limiting
- Distributed Locking

### 2.6 Dokumentenspeicher: MinIO

- S3-kompatibel
- Self-hosted möglich für Schweizer Datenschutz
- Ersetzt binDocument/varbinary-Spalten in der DB
- Skalierbar für Dokumente, Bilder, Signaturen

---

## 3. System-Architektur

### 3.1 Architektur-Übersicht

```mermaid
graph TB
    subgraph Clients
        WEB[Web App - React SPA]
        MOB[Mobile App - PWA]
        EXT[Externe Systeme]
    end

    subgraph Gateway[API Gateway - YARP]
        GW[Reverse Proxy + Rate Limiting + Auth]
    end

    subgraph Backend[Modular Monolith - .NET 9]
        subgraph SharedKernel[Shared Kernel]
            SK_AUTH[Auth Module]
            SK_I18N[i18n Module]
            SK_AUDIT[Audit Module]
            SK_TENANT[Tenant Module]
        end

        subgraph BusinessModules[Business Modules]
            MOD_ADDR[Address]
            MOD_CUST[Customer]
            MOD_ORDER[Order]
            MOD_QUOT[Quotation]
            MOD_INV[Invoice]
            MOD_WARE[Warehouse]
            MOD_ITEM[Item]
            MOD_EMPL[Employee]
            MOD_DISP[Disposition]
            MOD_DOC[Document]
            MOD_PROJ[Project]
            MOD_FIN[Finance]
        end
    end

    subgraph DataLayer[Datenschicht]
        PG[(PostgreSQL 17)]
        RD[(Redis 8)]
        MIO[(MinIO S3)]
        MQ[Message Bus]
    end

    subgraph ExternalSystems[Externe Integrationen]
        ABACUS[Abacus Buchhaltung]
        ABEX[ABEX Adresssystem]
        SMS[SMS Gateway Swisscom]
        SCAN[Scanner Barcode RFID]
    end

    WEB --> GW
    MOB --> GW
    EXT --> GW
    GW --> Backend
    Backend --> PG
    Backend --> RD
    Backend --> MIO
    Backend --> MQ
    MOD_FIN --> ABACUS
    MOD_ADDR --> ABEX
    MOD_DISP --> SMS
    MOD_WARE --> SCAN
```

### 3.2 Schichten-Architektur pro Modul

Jedes Modul folgt der **Clean Architecture** mit vier Schichten:

```mermaid
graph TB
    subgraph CleanArch[Modul - z.B. Order]
        API[API Layer<br/>Controllers, Endpoints, Middleware]
        APP[Application Layer<br/>Commands, Queries, Handlers, DTOs]
        DOM[Domain Layer<br/>Entities, Value Objects, Domain Events]
        INF[Infrastructure Layer<br/>Repositories, External Services, EF Config]
    end

    API --> APP
    APP --> DOM
    INF --> DOM
    APP -.->|via Interface| INF

    style DOM fill:#e1f5fe
    style APP fill:#f3e5f5
    style API fill:#e8f5e9
    style INF fill:#fff3e0
```

**Schichten-Regeln:**

- **Domain Layer:** Keine Abhängigkeiten. Enthält Entities, Value Objects, Domain Events, Repository-Interfaces
- **Application Layer:** Abhängig nur von Domain. Enthält Commands, Queries, Handlers, DTOs, Validators
- **Infrastructure Layer:** Implementiert Domain-Interfaces. Enthält EF Core Repositories, externe Service-Clients
- **API Layer:** Enthält Controller/Endpoints, Middleware, Request/Response-Mapping

### 3.3 CQRS Pattern

```mermaid
graph LR
    subgraph CommandSide[Command Side - Schreibend]
        CC[CreateOrderCommand]
        CV[CreateOrderValidator]
        CH[CreateOrderHandler]
        CR[OrderRepository.Save]
    end

    subgraph QuerySide[Query Side - Lesend]
        QC[GetOrderListQuery]
        QH[GetOrderListHandler]
        QR[ReadRepository.GetList]
    end

    CC --> CV --> CH --> CR
    QC --> QH --> QR

    CR --> DB[(PostgreSQL)]
    QR --> DB
    QR --> CACHE[(Redis Cache)]
```

### 3.4 Modul-Kommunikation

Module kommunizieren **nicht direkt** miteinander, sondern über:

1. **Domain Events** — asynchron via MassTransit InMemory
2. **Shared Contracts** — Interfaces im Shared Kernel
3. **Integration Events** — für modulübergreifende Workflows

```mermaid
graph LR
    OM[Order Module] -->|OrderCreatedEvent| MB[Message Bus]
    MB -->|Handle| IM[Invoice Module]
    MB -->|Handle| WM[Warehouse Module]
    MB -->|Handle| DM[Document Module]

    OM -->|ICustomerService| SK[Shared Kernel]
    SK -->|Resolve| CM[Customer Module]
```

### 3.5 Projekt-Struktur

```
src/
├── Helios.Api/                          # API Host + Startup
│   ├── Program.cs
│   ├── appsettings.json
│   └── Middleware/
├── Helios.Shared/                       # Shared Kernel
│   ├── Domain/                          # Base Entities, Value Objects
│   ├── Application/                     # Shared Behaviors, Interfaces
│   ├── Infrastructure/                  # Shared DB Context, Caching
│   └── Contracts/                       # Cross-Module Interfaces
├── Modules/
│   ├── Helios.Modules.Order/
│   │   ├── Domain/
│   │   │   ├── Entities/
│   │   │   ├── ValueObjects/
│   │   │   ├── Events/
│   │   │   └── Interfaces/
│   │   ├── Application/
│   │   │   ├── Commands/
│   │   │   ├── Queries/
│   │   │   ├── DTOs/
│   │   │   └── Validators/
│   │   ├── Infrastructure/
│   │   │   ├── Persistence/
│   │   │   ├── Configurations/
│   │   │   └── Services/
│   │   └── Api/
│   │       ├── Controllers/
│   │       └── Endpoints/
│   ├── Helios.Modules.Customer/
│   ├── Helios.Modules.Quotation/
│   ├── Helios.Modules.Invoice/
│   ├── Helios.Modules.Warehouse/
│   ├── Helios.Modules.Item/
│   ├── Helios.Modules.Employee/
│   ├── Helios.Modules.Disposition/
│   ├── Helios.Modules.Document/
│   ├── Helios.Modules.Project/
│   ├── Helios.Modules.Address/
│   └── Helios.Modules.Finance/
├── Helios.Migrator/                     # Datenmigrations-Tool
└── tests/
    ├── Helios.UnitTests/
    ├── Helios.IntegrationTests/
    └── Helios.E2ETests/
```

---

## 4. Domain-Modell — DDD Bounded Contexts

### 4.1 Context Map

```mermaid
graph TB
    subgraph CoreDomain[Core Domain - Höchste Priorität]
        BC_ORDER[Order Management<br/>95 SPs - Aufträge Tasks Ressourcen]
        BC_QUOT[Quotation Management<br/>Offerten Kalkulationen]
        BC_DISP[Disposition<br/>Ressourcenplanung Scheduling]
    end

    subgraph SupportingDomain[Supporting Domain]
        BC_CUST[Customer Management<br/>32 SPs - CRM Mietkonten]
        BC_WARE[Warehouse Management<br/>55 SPs - WMS Lagerstruktur]
        BC_INV[Invoicing<br/>36 SPs - Faktura ESR QR]
        BC_ITEM[Item Management<br/>83 SPs - Artikel Preise SN]
        BC_PROJ[Project Management<br/>Checklisten Workflow]
    end

    subgraph GenericDomain[Generic Domain]
        BC_ADDR[Address Management<br/>19 SPs - Adressen ABEX]
        BC_EMPL[Employee Management<br/>25 SPs - Personal Fahrzeuge]
        BC_DOC[Document Management<br/>22 SPs - DMS Druckservice]
        BC_FIN[Finance Integration<br/>17 SPs - Abacus]
        BC_SYS[System Administration<br/>67 SPs - User Rollen Rechte]
        BC_I18N[Internationalization<br/>11 SPs - Texte Sprachen]
    end

    BC_ORDER --> BC_QUOT
    BC_ORDER --> BC_CUST
    BC_ORDER --> BC_ADDR
    BC_ORDER --> BC_WARE
    BC_ORDER --> BC_INV
    BC_ORDER --> BC_DISP
    BC_INV --> BC_FIN
    BC_WARE --> BC_ITEM
    BC_CUST --> BC_ADDR
    BC_DOC --> BC_ORDER
    BC_DOC --> BC_QUOT
    BC_DOC --> BC_INV
```

### 4.2 Bounded Context Details

#### 4.2.1 Order Management — Kern-Domäne

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblOrder (80 Spalten) | Order | 157K |
| tblOrderTask (43 Spalten) | OrderTask | 417K |
| tblOrderTaskResource (30 Spalten) | OrderTaskResource | 798K |
| tblOrderDetail (36 Spalten) | OrderDetail | 1.3M |
| tblOrderCarrier (53 Spalten) | OrderCarrier | 23K |
| tblOrderAddress (28 Spalten) | OrderAddress | 791K |
| tblOrderCalculation (39 Spalten) | OrderCalculation | 80K |
| tblOrderClaim (25 Spalten) | OrderClaim | 874 |
| tblPostOrderTask | PostOrderTask | 392K |
| tblPostOrderDetail | PostOrderDetail | 118K |
| tblPostOrderTaskResource | PostOrderTaskResource | 367K |

**Aggregate Roots:**

- `Order` — Zentrale Entität, aufgeteilt in Value Objects
- `OrderTask` — Aufgaben innerhalb eines Auftrags
- `OrderCarrier` — Transport-Informationen See/Luft/Land

**Value Objects:**

- `OrderNumber`, `OrderStatus`, `Money`, `DateRange`
- `CarrierInfo` mit BL-Nummer, AWB, Container
- `TransportMode` — See, Luft, Land

**Domain Events:**

- `OrderCreatedEvent`, `OrderStatusChangedEvent`
- `OrderTaskAssignedEvent`, `OrderCompletedEvent`
- `OrderInvoiceRequestedEvent`

#### 4.2.2 Quotation Management

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblQuotation (86 Spalten) | Quotation | 64K |
| tblQuotationTask (21 Spalten) | QuotationTask | 101K |
| tblQuotationDetail (30 Spalten) | QuotationDetail | 468K |
| tblQuotationCarrier (52 Spalten) | QuotationCarrier | 36K |
| tblQuotationCalculation (39 Spalten) | QuotationCalculation | 139K |
| tblQuotationAddress (26 Spalten) | QuotationAddress | 127K |
| tblQuotationDocument (14 Spalten) | QuotationDocument | 3.9K |

**Domain Events:**

- `QuotationCreatedEvent`, `QuotationAcceptedEvent`
- `QuotationConvertedToOrderEvent`

#### 4.2.3 Customer Management

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblCustomer (39 Spalten) | Customer | 35K |
| tblCustRentAccount (14 Spalten) | RentAccount | 15K |
| tblCustRentAccountDetail (18 Spalten) | RentAccountDetail | 72K |
| tblCustRentGoods (58 Spalten) | RentGoods | 125K |
| tblCustRentGoodsJournal (32 Spalten) | RentGoodsJournal | 117K |
| tblCustRentAccountJournal (23 Spalten) | RentAccountJournal | 1.5M |

**Spezial-Features:**

- **OZL/ZFL** — Offenes Zolllager / Zollfreilager für Kunsttransport
- **Mietartikel-System** — Vermietung von Umzugsmaterial mit periodischer Abrechnung
- **Kundengüter** — Verwaltung eingelagerter Kunstobjekte mit Versicherungswerten

#### 4.2.4 Warehouse Management

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblWarehouse (24 Spalten) | Warehouse | 17 |
| tblWarehouseFloor (9 Spalten) | WarehouseFloor | 41 |
| tblWarehouseDetail (11 Spalten) | WarehouseRow | 789 |
| tblWarehouseBin (13 Spalten) | WarehouseBin | 756 |
| tblWarehouseMapping (10 Spalten) | WarehouseMapping | 1805 |
| tblWarehouseJournal (29 Spalten) | WarehouseJournal | 1.8M |
| tblWarehouseShare (9 Spalten) | WarehouseShare | 820 |
| tblWarehouseRack (9 Spalten) | WarehouseRack | 114 |

**Hierarchische Lagerstruktur:**

```mermaid
graph TD
    WH[Warehouse - Lager] --> FL[Floor - Stockwerk]
    FL --> RW[Row - Reihe / Detail]
    RW --> BN[Bin - Fach]
    BN --> RK[Rack - Gestell]
    
    WH --> MP[Mapping - Hierarchie]
    MP --> SH[Share - Geteilte Plätze]
```

#### 4.2.5 Invoice Management

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblInvoice (56 Spalten) | Invoice | 247K |
| tblInvoiceDetail (45 Spalten) | InvoiceDetail | 776K |
| tblInvoiceItemPeriod (18 Spalten) | InvoiceItemPeriod | 71K |
| tblInvoiceCostCenter (17 Spalten) | InvoiceCostCenter | 0 |

**Spezial-Features:**

- **Serienfakturierung** — Batch-Rechnungserstellung für Mietartikel
- **ESR/QR-Referenzen** — Schweizer Zahlungsreferenzen
- **Abacus-Transfer** — Automatischer Rechnungstransfer

#### 4.2.6 Item Management

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblItem (49 Spalten) | Item | 832 |
| tblItemSerialNo (12 Spalten) | ItemSerialNumber | 100K |
| tblItemSerialNoJournal (18 Spalten) | SerialNumberJournal | 3.1M |
| tblItemPrice / tblItemPriceDetail | ItemPrice | 17K |
| tblItemCategory (9 Spalten) | ItemCategory | 30 |
| tblItemGroup (14 Spalten) | ItemGroup | 10 |

#### 4.2.7 Employee Management

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblEmployee (13 Spalten) | Employee | 1180 |
| tblEmployeeAddress (37 Spalten) | EmployeeAddress | 1568 |
| tblEmployeeDetail (11 Spalten) | EmployeeDetail | 5280 |
| tblEmployeeLeaveDetail (13 Spalten) | EmployeeLeave | 268K |
| tblVehicle (58 Spalten) | Vehicle | 237 |
| tblVehicleLeaveDetail (12 Spalten) | VehicleLeave | 21K |
| tblTempResource (24 Spalten) | TemporaryResource | 3404 |

#### 4.2.8 Document Management

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblDocument (15 Spalten) | Document | 233K |
| tblDocumentGroup (13 Spalten) | DocumentGroup | 15K |
| tblTextDocument (17 Spalten) | TextDocument | 167 |
| xst_PrintServiceQueue (14 Spalten) | PrintJob | 90K |
| xst_PrintJob / xst_PrintJobDetail | PrintJobConfig | 345 |

#### 4.2.9 Project Management

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblProject (27 Spalten) | Project | 69K |
| tblProjectDetail (11 Spalten) | ProjectDetail | 194K |
| tblProjectDetailStep (13 Spalten) | ProjectStep | 3.2M |
| tblProjectChecklist (13 Spalten) | Checklist | 280 |
| tblProjectChecklistDetail (17 Spalten) | ChecklistItem | 4048 |

#### 4.2.10 Finance Integration

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblLedgerAccount (11 Spalten) | LedgerAccount | 26 |
| tblBank (29 Spalten) | BankAccount | 4 |
| xst_TransactionLog (4 Spalten) | TransactionLog | 200K |

#### 4.2.11 System Administration

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Entity | Zeilen |
|-------------|-----------|--------|
| tblUser (33 Spalten) | User | 657 |
| tblRole (9 Spalten) | Role | 23 |
| tblRoleDetail (11 Spalten) | Permission | 476 |
| tblUserCompany (14 Spalten) | UserTenantAssignment | 613 |
| tblCompany (31 Spalten) | Tenant | 1 |
| tblCompanyDepartment (25 Spalten) | Department | 27 |
| tblCompanyDepartmentBranch (12 Spalten) | Branch | 65 |

---

## 5. Datenbank-Design

### 5.1 Schema-Strategie

Wir verwenden **Schema-per-Module** in PostgreSQL:

```sql
CREATE SCHEMA core_order;       -- Aufträge
CREATE SCHEMA core_quotation;   -- Offerten
CREATE SCHEMA core_disposition; -- Disposition
CREATE SCHEMA sup_customer;     -- Kunden
CREATE SCHEMA sup_warehouse;    -- Lager
CREATE SCHEMA sup_invoice;      -- Rechnungen
CREATE SCHEMA sup_item;         -- Artikel
CREATE SCHEMA sup_project;      -- Projekte
CREATE SCHEMA gen_address;      -- Adressen
CREATE SCHEMA gen_employee;     -- Personal
CREATE SCHEMA gen_document;     -- Dokumente
CREATE SCHEMA gen_finance;      -- Finanzen
CREATE SCHEMA gen_system;       -- System/Admin
CREATE SCHEMA gen_i18n;         -- Mehrsprachigkeit
CREATE SCHEMA shared;           -- Shared Kernel
```

### 5.2 Multi-Tenancy-Strategie

**Ansatz: Shared Database, Shared Schema mit Row-Level Security**

```sql
-- Tenant-Kontext setzen (via Middleware bei jedem Request)
SET app.current_tenant_id = '1';

-- Row-Level Security Policy
CREATE POLICY tenant_isolation ON core_order.orders
    USING (company_id = current_setting('app.current_tenant_id')::int);
```

**Mandanten-Hierarchie wie im Altsystem:**

- `company_id` — Mandant (tblCompany)
- `department_id` — Abteilung (tblCompanyDepartment)
- `branch_id` — Filiale (tblCompanyDepartmentBranch)

### 5.3 Naming Conventions

| Alt (SQL Server) | Neu (PostgreSQL) | Bemerkung |
|-------------------|-----------------|-----------|
| tblOrder | core_order.orders | Schema + Plural |
| intOrderID | id (UUID) | UUID statt Auto-Increment |
| intCompanyID | company_id | snake_case |
| dbStatus = D | deleted_at TIMESTAMPTZ | Soft Delete mit Timestamp |
| intCreatedBy | created_by UUID | Referenz auf User |
| dtmCreatedDate | created_at TIMESTAMPTZ | Mit Zeitzone |
| intText1_tx_key | Direkte Relation zu translations | Kein Indirektions-System |
| strName | name | Lowercase |
| decAmount | amount | Ohne Prefix |
| IsActive | is_active | Boolean statt Int |

### 5.4 Kern-Tabellen-Design — Beispiel Order

```sql
CREATE TABLE core_order.orders (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    order_number    SERIAL UNIQUE,
    company_id      INT NOT NULL,
    department_id   INT NOT NULL,
    branch_id       INT,
    customer_id     UUID NOT NULL,
    project_id      UUID,
    quotation_id    UUID,
    status          VARCHAR(20) NOT NULL DEFAULT 'draft',
    order_type      VARCHAR(20) NOT NULL,
    order_date      DATE NOT NULL,
    origin_address  JSONB,
    dest_address    JSONB,
    currency_id     INT NOT NULL,
    total_amount    DECIMAL(18,4) DEFAULT 0,
    vat_amount      DECIMAL(18,4) DEFAULT 0,
    transport_mode  VARCHAR(20),
    remarks         TEXT,
    created_by      UUID NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_by      UUID,
    updated_at      TIMESTAMPTZ,
    deleted_at      TIMESTAMPTZ
);

CREATE TABLE core_order.order_tasks (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    order_id        UUID NOT NULL REFERENCES core_order.orders(id),
    task_number     INT NOT NULL,
    task_date       DATE NOT NULL,
    time_from       TIME,
    time_to         TIME,
    status          VARCHAR(20) NOT NULL DEFAULT 'planned',
    description     TEXT,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    deleted_at      TIMESTAMPTZ
);

CREATE TABLE core_order.order_task_resources (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    order_task_id   UUID NOT NULL REFERENCES core_order.order_tasks(id),
    resource_type   VARCHAR(20) NOT NULL, -- employee, vehicle, temporary
    resource_id     UUID NOT NULL,
    time_from       TIME,
    time_to         TIME,
    status          VARCHAR(20) DEFAULT 'assigned',
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    deleted_at      TIMESTAMPTZ
);

CREATE TABLE core_order.order_details (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    order_id        UUID NOT NULL REFERENCES core_order.orders(id),
    item_id         UUID,
    position        INT NOT NULL,
    description     TEXT,
    quantity        DECIMAL(18,4),
    unit_price      DECIMAL(18,4),
    total_price     DECIMAL(18,4),
    vat_id          INT,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    deleted_at      TIMESTAMPTZ
);
```

### 5.5 Journal-Tabellen mit Partitioning

Die grössten Tabellen im Altsystem sind Journal-Tabellen. Diese werden partitioniert:

```sql
-- Warehouse Journal: 1.8 Mio. Einträge
CREATE TABLE sup_warehouse.warehouse_journals (
    id              UUID NOT NULL DEFAULT gen_random_uuid(),
    warehouse_id    UUID NOT NULL,
    bin_id          UUID,
    movement_type   VARCHAR(20) NOT NULL,
    quantity        DECIMAL(18,4),
    reference_type  VARCHAR(50),
    reference_id    UUID,
    journal_date    DATE NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (id, journal_date)
) PARTITION BY RANGE (journal_date);

-- Automatische Partition-Erstellung pro Jahr
CREATE TABLE sup_warehouse.wj_2024 PARTITION OF sup_warehouse.warehouse_journals
    FOR VALUES FROM ('2024-01-01') TO ('2025-01-01');
CREATE TABLE sup_warehouse.wj_2025 PARTITION OF sup_warehouse.warehouse_journals
    FOR VALUES FROM ('2025-01-01') TO ('2026-01-01');
CREATE TABLE sup_warehouse.wj_2026 PARTITION OF sup_warehouse.warehouse_journals
    FOR VALUES FROM ('2026-01-01') TO ('2027-01-01');

-- Item Serial Number Journal: 3.1 Mio. Einträge
CREATE TABLE sup_item.serial_number_journals (
    id              UUID NOT NULL DEFAULT gen_random_uuid(),
    serial_no_id    UUID NOT NULL,
    movement_type   VARCHAR(20) NOT NULL,
    reference_type  VARCHAR(50),
    reference_id    UUID,
    journal_date    DATE NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (id, journal_date)
) PARTITION BY RANGE (journal_date);
```

### 5.6 Übersetzungs-Tabellen

Statt des proprietären tblTextKey/tblTextDetail-Systems mit 9.3 Mio. Einträgen:

```sql
-- Für Entity-Felder (Artikelname, Beschreibungen etc.)
CREATE TABLE gen_i18n.translations (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    entity_type     VARCHAR(50) NOT NULL,
    entity_id       UUID NOT NULL,
    field_name      VARCHAR(50) NOT NULL,
    language_code   VARCHAR(5) NOT NULL,
    value           TEXT NOT NULL,
    created_at      TIMESTAMPTZ DEFAULT NOW(),
    UNIQUE (entity_type, entity_id, field_name, language_code)
);

CREATE INDEX idx_translations_lookup
    ON gen_i18n.translations (entity_type, entity_id, language_code);

-- Für UI-Labels
CREATE TABLE gen_i18n.ui_translations (
    key             VARCHAR(200) PRIMARY KEY,
    de              TEXT NOT NULL,
    fr              TEXT,
    it              TEXT,
    en              TEXT
);
```

### 5.7 ER-Diagramm Kern-Entitäten

```mermaid
erDiagram
    COMPANY ||--o{ DEPARTMENT : has
    DEPARTMENT ||--o{ BRANCH : has

    CUSTOMER ||--|| ADDRESS : references
    CUSTOMER ||--o{ RENT_ACCOUNT : has
    RENT_ACCOUNT ||--o{ RENT_ACCOUNT_DETAIL : contains
    CUSTOMER ||--o{ RENT_GOODS : stores

    QUOTATION ||--o{ QUOTATION_TASK : contains
    QUOTATION ||--o{ QUOTATION_DETAIL : has

    ORDER ||--o{ ORDER_TASK : contains
    ORDER ||--o{ ORDER_DETAIL : has
    ORDER ||--o{ ORDER_CARRIER : has
    ORDER_TASK ||--o{ TASK_RESOURCE : assigns

    ORDER }o--|| CUSTOMER : belongs_to
    ORDER }o--o| QUOTATION : created_from

    INVOICE ||--o{ INVOICE_DETAIL : contains
    INVOICE }o--|| CUSTOMER : billed_to
    INVOICE }o--o| ORDER : references

    WAREHOUSE ||--o{ WAREHOUSE_FLOOR : has
    WAREHOUSE_FLOOR ||--o{ WAREHOUSE_ROW : has
    WAREHOUSE_ROW ||--o{ WAREHOUSE_BIN : has

    ITEM ||--o{ ITEM_SERIAL_NO : tracks
    ITEM ||--o{ ITEM_PRICE : has

    EMPLOYEE ||--o{ EMPLOYEE_LEAVE : has
    VEHICLE ||--o{ VEHICLE_LEAVE : has
```

---

## 6. API-Design

### 6.1 Grundprinzipien

- **RESTful API** mit OpenAPI 3.1 Spezifikation
- **Versionierung** via URL-Prefix: `/api/v1/...`
- **Konsistente Antwortstruktur** mit Result-Pattern
- **Pagination** via Cursor-based oder Offset-based
- **Filtering** via Query-Parameter
- **Sorting** via `sort` Parameter
- **Field Selection** via `fields` Parameter

### 6.2 Standard-Antwortformat

```json
{
  "success": true,
  "data": { },
  "meta": {
    "page": 1,
    "pageSize": 25,
    "totalCount": 1234,
    "totalPages": 50
  },
  "errors": []
}
```

### 6.3 API-Endpunkte pro Modul

#### Order Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/orders | Auftragsliste | usp_ORDE_GetOrderList |
| GET | /api/v1/orders/:id | Auftrag Detail | usp_ORDE_InitOrder |
| POST | /api/v1/orders | Auftrag erstellen | usp_ORDE_NewOrder |
| PUT | /api/v1/orders/:id | Auftrag aktualisieren | usp_ORDE_SaveOrder |
| DELETE | /api/v1/orders/:id | Auftrag löschen (Soft) | usp_ORDE_DeleteOrder |
| POST | /api/v1/orders/:id/tasks | Task hinzufügen | usp_ORDE_NewOrderTask |
| PUT | /api/v1/orders/:id/tasks/:tid | Task aktualisieren | usp_ORDE_SaveOrderTask |
| POST | /api/v1/orders/:id/tasks/:tid/resources | Ressource zuweisen | usp_ORDE_SaveOrderTaskResource |
| GET | /api/v1/orders/:id/details | Positionen | usp_ORDE_GetOrderDetail |
| POST | /api/v1/orders/:id/details | Position hinzufügen | usp_ORDE_NewOrderDetail |
| GET | /api/v1/orders/:id/carrier | Carrier-Info | usp_ORDE_GetOrderCarrier |
| POST | /api/v1/orders/:id/carrier | Carrier erstellen | usp_ORDE_NewOrderCarrier |
| GET | /api/v1/orders/:id/documents | Dokumente | usp_ORDE_GetOrderDocument |
| POST | /api/v1/orders/from-quotation/:qid | Aus Offerte erstellen | usp_ORDE_CopyFromQuotation |

#### Quotation Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/quotations | Offertenliste | usp_QUOT_GetQuotationList |
| GET | /api/v1/quotations/:id | Offerte Detail | usp_QUOT_InitQuotation |
| POST | /api/v1/quotations | Offerte erstellen | usp_QUOT_NewQuotation |
| PUT | /api/v1/quotations/:id | Offerte aktualisieren | usp_QUOT_SaveQuotation |
| POST | /api/v1/quotations/:id/convert | In Auftrag umwandeln | usp_QUOT_ConvertToOrder |
| GET | /api/v1/quotations/:id/tasks | Tasks | usp_QUOT_GetQuotationTask |
| GET | /api/v1/quotations/:id/details | Positionen | usp_QUOT_GetQuotationDetail |
| GET | /api/v1/quotations/:id/calculations | Kalkulationen | usp_QUOT_GetQuotationCalculation |

#### Customer Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/customers | Kundenliste | usp_CUST_GetCustomerList |
| GET | /api/v1/customers/:id | Kunde Detail | usp_CUST_GetCustomer |
| POST | /api/v1/customers | Kunde erstellen | usp_CUST_NewCustomer |
| PUT | /api/v1/customers/:id | Kunde aktualisieren | usp_CUST_SaveCustomer |
| GET | /api/v1/customers/:id/rent-accounts | Mietkonten | usp_CUST_RENT_InitRentAccount |
| GET | /api/v1/customers/:id/rent-goods | Kundengüter | usp_CUST_GetCustRentGoodsList |
| POST | /api/v1/customers/:id/rent-goods | Gut einlagern | usp_CUST_NewCustRentGoods |
| PUT | /api/v1/customers/:id/rent-goods/:gid | Gut aktualisieren | usp_CUST_SaveCustRentGoods |
| GET | /api/v1/customers/:id/rent-goods/:gid/journal | Bewegungshistorie | usp_CUST_GetCustRentGoodsJournal |

#### Warehouse Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/warehouses | Lagerliste | usp_WARE_GetWarehouse |
| GET | /api/v1/warehouses/:id | Lager Detail | usp_WARE_InitWarehouse |
| GET | /api/v1/warehouses/:id/structure | Hierarchie | usp_WARE_GetRecursiveWarehouseMapping |
| POST | /api/v1/warehouses/:id/move-in | Einlagerung | SDsp_WARE_SaveMoveIn |
| POST | /api/v1/warehouses/:id/move-out | Auslagerung | SDsp_WARE_SaveMoveOut |
| POST | /api/v1/warehouses/:id/move-item | Umlagerung | SDsp_WARE_SaveMoveItem |
| GET | /api/v1/warehouses/:id/journal | Lagerbewegungen | usp_WARE_GetWarehouseJournal |
| POST | /api/v1/warehouses/:id/inventory | Inventur starten | usp_WARE_NewWarehouseInventory |

#### Invoice Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/invoices | Rechnungsliste | usp_INVO_GetInvoiceList |
| GET | /api/v1/invoices/:id | Rechnung Detail | usp_INVOv2_InitGetInvoice |
| POST | /api/v1/invoices | Rechnung erstellen | usp_INVOv2_NewInvoice |
| PUT | /api/v1/invoices/:id | Rechnung aktualisieren | usp_INVOv2_SaveInvoice |
| POST | /api/v1/invoices/:id/send | Rechnung versenden | usp_INVO_SendInvoice |
| POST | /api/v1/invoices/batch | Serienfakturierung | usp_INVOv3_InitInvoiceMakeRentItem |
| GET | /api/v1/invoices/:id/payment-ref | ESR/QR Referenz | usp_INVO_GetPaymentReference |
| POST | /api/v1/invoices/:id/copy | Rechnung kopieren | usp_INVOv2_CopyInvoice |

#### Item Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/items | Artikelliste | usp_ITEM_GetItemList |
| GET | /api/v1/items/:id | Artikel Detail | usp_ITEM_GetItem |
| POST | /api/v1/items | Artikel erstellen | usp_ITEM_NewItem |
| PUT | /api/v1/items/:id | Artikel aktualisieren | usp_ITEM_SaveItem |
| GET | /api/v1/items/:id/serial-numbers | Seriennummern | usp_ITEM_GetItemSerialNo |
| GET | /api/v1/items/:id/serial-numbers/:sid/journal | SN-Bewegungen | usp_ITEM_GetItemSerialNoJournal |
| GET | /api/v1/items/:id/prices | Preisliste | usp_ITEM_GetItemPrice |
| GET | /api/v1/item-categories | Kategorien | usp_ITEM_GetItemCategory |

#### Employee Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/employees | Mitarbeiterliste | usp_EMPL_GetEmployeeList |
| GET | /api/v1/employees/:id | Mitarbeiter Detail | usp_EMPL_GetEmployee |
| GET | /api/v1/employees/:id/leaves | Abwesenheiten | usp_EMPL_GetEmployeeLeaveDetail |
| GET | /api/v1/vehicles | Fahrzeugliste | usp_VEHI_GetVehicleList |
| GET | /api/v1/vehicles/:id | Fahrzeug Detail | usp_VEHI_GetVehicle |
| GET | /api/v1/temporary-resources | Temporärpersonal | usp_TEMP_GetTempResourceList |

#### Disposition

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/disposition/schedule | Tagesplanung | usp_DISP_GetSchedule |
| PUT | /api/v1/disposition/assign | Ressource zuweisen | usp_DISP_AssignResource |
| POST | /api/v1/disposition/sms-notify | SMS senden | usp_SMS_SendNotification |

#### Address Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/addresses | Adressliste | usp_ADDR_GetAddress |
| GET | /api/v1/addresses/:id | Adresse Detail | usp_ADDR_InitAddress |
| POST | /api/v1/addresses | Adresse erstellen | usp_ADDR_NewAddress |
| PUT | /api/v1/addresses/:id | Adresse aktualisieren | usp_ADDR_SaveAddress |
| GET | /api/v1/addresses/:id/contacts | Kontakte | usp_ADDR_GetAddressContact |
| GET | /api/v1/addresses/:id/journal | Journal | usp_ADDR_GetAddressJournal |
| GET | /api/v1/addresses/search/abex | ABEX-Suche | vw_SYST_ExternalAddressABEX |

#### Document Management

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/documents | Dokumentliste | usp_DOCU_GetDocumentList |
| GET | /api/v1/documents/:id | Dokument Detail | usp_DOCU_GetDocument |
| POST | /api/v1/documents | Dokument hochladen | usp_DOCU_NewDocument |
| POST | /api/v1/documents/generate | Dokument generieren | usp_DOCU_GenerateDocument |
| GET | /api/v1/print-queue | Druckwarteschlange | usp_PRNT_GetPrintQueue |
| POST | /api/v1/print-queue | Druckauftrag erstellen | usp_PRNT_NewPrintJob |

#### System Administration

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/admin/users | Benutzerliste | usp_COMM_GetUser |
| POST | /api/v1/admin/users | Benutzer erstellen | usp_SYST_NewUser |
| GET | /api/v1/admin/roles | Rollenliste | usp_COMM_GetRole |
| GET | /api/v1/admin/companies | Mandanten | usp_COMM_GetCompany |
| GET | /api/v1/admin/type-masters | Stammdaten-Codes | usp_COMM_GetTypeMaster |
| GET | /api/v1/common/countries | Länder | usp_COMM_GetCountry |
| GET | /api/v1/common/currencies | Währungen | usp_COMM_GetCurrency |
| GET | /api/v1/common/vat | MwSt-Sätze | usp_COMM_GetVAT |

#### Excel-Reports

| Methode | Endpunkt | Beschreibung | Alt-SP |
|---------|----------|-------------|--------|
| GET | /api/v1/reports/addresses | Adress-Report | Esp_EXCEL_Adressen |
| GET | /api/v1/reports/address-revenue | Umsatz-Report | Esp_EXCEL_AdressenUmsatz |
| GET | /api/v1/reports/resource-count | Ressourcen-Report | Esp_EXCEL_AnzahlRessourcen |
| GET | /api/v1/reports/top50-customers | Top-50-Kunden | Esp_EXCEL_Top50Kunden |
| GET | /api/v1/reports/customer-storage | Kunden an Lager | Esp_EXCEL_KundeAnLager |
| GET | /api/v1/reports/batch-invoice-compare | Serienfakt.-Vergleich | Esp_EXCEL_SerienfakturierungVergleich |

---

## 7. Frontend-Architektur

### 7.1 Anwendungsstruktur

```
frontend/
├── src/
│   ├── app/                    # App-Konfiguration, Router, Providers
│   ├── shared/                 # Shared Components, Hooks, Utils
│   │   ├── components/         # Wiederverwendbare UI-Komponenten
│   │   ├── hooks/              # Custom Hooks
│   │   ├── lib/                # Utilities, API-Client
│   │   ├── i18n/               # Übersetzungen
│   │   └── types/              # Shared TypeScript Types
│   ├── features/               # Feature-Module (1:1 zu Backend-Modulen)
│   │   ├── orders/
│   │   │   ├── components/     # Order-spezifische Komponenten
│   │   │   ├── hooks/          # Order-spezifische Hooks
│   │   │   ├── pages/          # Order-Seiten
│   │   │   ├── api/            # Order API-Calls
│   │   │   └── types/          # Order Types
│   │   ├── quotations/
│   │   ├── customers/
│   │   ├── warehouses/
│   │   ├── invoices/
│   │   ├── items/
│   │   ├── employees/
│   │   ├── disposition/
│   │   ├── documents/
│   │   ├── projects/
│   │   ├── addresses/
│   │   ├── finance/
│   │   └── admin/
│   └── layouts/                # Layout-Komponenten
├── public/
└── package.json
```

### 7.2 Haupt-UI-Bereiche

```mermaid
graph TB
    subgraph MainLayout[Haupt-Layout]
        NAV[Sidebar Navigation]
        TOP[Top Bar - Mandant, Sprache, User]
        DASH[Dashboard]
    end

    subgraph Features[Feature-Bereiche]
        F_ORD[Aufträge<br/>Liste, Detail, Tasks, Ressourcen]
        F_QUO[Offerten<br/>Liste, Detail, Kalkulation]
        F_CUS[Kunden<br/>Liste, Detail, Mietkonten, Güter]
        F_WAR[Lager<br/>Struktur, Bewegungen, Inventur]
        F_INV[Rechnungen<br/>Liste, Detail, Serienfakturierung]
        F_ITE[Artikel<br/>Liste, Preise, Seriennummern]
        F_DIS[Disposition<br/>Drag-Drop Planung, SMS]
        F_EMP[Personal<br/>Mitarbeiter, Fahrzeuge, Temp]
        F_DOC[Dokumente<br/>DMS, Druckservice]
        F_ADR[Adressen<br/>CRM, Kontakte, Journal]
        F_ADM[Administration<br/>User, Rollen, Mandanten]
        F_REP[Reports<br/>Excel-Exporte, Dashboards]
    end

    DASH --> Features
```

### 7.3 Disposition — Drag and Drop UI

Die Disposition ist das komplexeste UI-Feature. Es ermöglicht die visuelle Planung von Ressourcen:

```mermaid
graph LR
    subgraph DispositionView[Dispositions-Ansicht]
        TL[Timeline - Tagesansicht]
        RL[Ressourcen-Liste<br/>Mitarbeiter + Fahrzeuge]
        OL[Auftrags-Liste<br/>Offene Tasks]
    end

    subgraph DragDrop[Drag and Drop]
        DR[Drag: Ressource aus Liste]
        DP[Drop: Auf Task in Timeline]
        RS[Resize: Zeitfenster anpassen]
    end

    RL --> DR --> DP --> TL
    TL --> RS
```

**Technologie:** `dnd-kit` für performantes Drag and Drop mit Touch-Support.

### 7.4 State Management

| State-Typ | Technologie | Beispiel |
|-----------|-------------|---------|
| Server State | TanStack Query | Aufträge, Kunden, Artikel |
| Client State | Zustand | UI-State, Filter, Sidebar |
| Form State | React Hook Form | Formulare |
| URL State | TanStack Router | Pagination, Filter, Tabs |

### 7.5 API-Client mit Type Safety

```typescript
// Automatisch generierte Types aus OpenAPI Spec
// via openapi-typescript + openapi-fetch

import createClient from 'openapi-fetch';
import type { paths } from './api-types'; // Auto-generated

const client = createClient<paths>({
  baseUrl: '/api/v1',
});

// Type-safe API Calls
const { data, error } = await client.GET('/orders', {
  params: {
    query: { page: 1, pageSize: 25, status: 'active' }
  }
});
```

---

## 8. Authentifizierung und Autorisierung

### 8.1 Authentifizierung

**Technologie:** ASP.NET Core Identity + JWT + Refresh Tokens

```mermaid
sequenceDiagram
    participant U as User/Browser
    participant API as API Gateway
    participant AUTH as Auth Module
    participant DB as PostgreSQL
    participant RD as Redis

    U->>API: POST /auth/login mit Credentials
    API->>AUTH: Validate Credentials
    AUTH->>DB: User + Passwort prüfen
    DB-->>AUTH: User gefunden
    AUTH->>RD: Refresh Token speichern
    AUTH-->>API: JWT Access Token + Refresh Token
    API-->>U: 200 OK mit Tokens

    U->>API: GET /orders mit Bearer Token
    API->>API: JWT validieren
    API->>AUTH: Tenant-Context setzen
    API-->>U: 200 OK mit Daten

    U->>API: POST /auth/refresh
    API->>AUTH: Refresh Token prüfen
    AUTH->>RD: Token validieren
    AUTH-->>API: Neuer Access Token
    API-->>U: 200 OK mit neuem Token
```

### 8.2 Autorisierung

**Mapping vom Altsystem:**

| Alt-Tabelle | Neu-Konzept |
|-------------|------------|
| tblUser | Identity User |
| tblRole | Application Role |
| tblRoleDetail | Permission Claims |
| tblUserCompany | Tenant Assignment |
| tblUserAuditRole | Audit Permissions |

**Berechtigungsmodell:**

```
User
  └── hat Rollen (pro Mandant/Abteilung)
       └── Rolle hat Permissions
            └── Permission = Resource + Action
                 z.B. "orders.create", "invoices.approve"
```

**Implementierung:**

```csharp
// Policy-based Authorization
[Authorize(Policy = "orders.create")]
public async Task<IActionResult> CreateOrder(CreateOrderCommand cmd)

// Resource-based Authorization
[Authorize(Policy = "orders.edit")]
public async Task<IActionResult> UpdateOrder(Guid id, UpdateOrderCommand cmd)
{
    var order = await _orderService.GetById(id);
    var authResult = await _authService.AuthorizeAsync(User, order, "OrderOwner");
    if (!authResult.Succeeded) return Forbid();
}
```

### 8.3 Multi-Tenancy im Auth-Flow

```mermaid
graph LR
    REQ[HTTP Request] --> MW1[Auth Middleware<br/>JWT validieren]
    MW1 --> MW2[Tenant Middleware<br/>Company aus Token]
    MW2 --> MW3[RLS Middleware<br/>SET app.current_tenant_id]
    MW3 --> CTRL[Controller]
    CTRL --> DB[(PostgreSQL<br/>RLS aktiv)]
```

---

## 9. Mehrsprachigkeits-Strategie

### 9.1 Übersicht

Das Altsystem verwendet ein proprietäres System mit `tblTextKey` (2.97 Mio.) und `tblTextDetail` (6.35 Mio.) — insgesamt 9.3 Mio. Einträge für 4 Sprachen.

### 9.2 Drei-Ebenen-Ansatz

```mermaid
graph TB
    subgraph Level1[Ebene 1: UI-Labels]
        L1[Statische Texte<br/>Buttons, Menüs, Fehlermeldungen<br/>i18next JSON-Dateien im Frontend]
    end

    subgraph Level2[Ebene 2: Entity-Übersetzungen]
        L2[Dynamische Texte<br/>Artikelnamen, Beschreibungen<br/>translations-Tabelle in PostgreSQL]
    end

    subgraph Level3[Ebene 3: Dokument-Texte]
        L3[Textbausteine<br/>Offerten-Texte, Rechnungstexte<br/>text_blocks-Tabelle mit Versionen]
    end
```

### 9.3 Ebene 1: UI-Labels — Frontend i18next

```json
{
  "orders": {
    "title": "Aufträge",
    "create": "Neuer Auftrag",
    "status": {
      "draft": "Entwurf",
      "confirmed": "Bestätigt",
      "in_progress": "In Bearbeitung",
      "completed": "Abgeschlossen"
    }
  },
  "customers": {
    "title": "Kunden",
    "rent_account": "Mietkonto",
    "rent_goods": "Kundengüter"
  }
}
```

### 9.4 Ebene 2: Entity-Übersetzungen — Backend

```csharp
// Translatable Entity Interface
public interface ITranslatable
{
    Guid Id { get; }
    string EntityType { get; }
}

// Translation Service
public class TranslationService : ITranslationService
{
    private readonly IRedisCache _cache;
    private readonly ITranslationRepository _repo;

    public async Task<string> GetTranslation(
        string entityType, Guid entityId,
        string fieldName, string languageCode)
    {
        var cacheKey = $"i18n:{entityType}:{entityId}:{fieldName}:{languageCode}";
        return await _cache.GetOrSetAsync(cacheKey, async () =>
            await _repo.GetTranslation(entityType, entityId, fieldName, languageCode)
        );
    }
}
```

### 9.5 Ebene 3: Textbausteine

```sql
CREATE TABLE gen_i18n.text_blocks (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    group_id        UUID NOT NULL,
    language_code   VARCHAR(5) NOT NULL,
    sort_order      INT NOT NULL,
    title           TEXT,
    content         TEXT NOT NULL,
    is_active       BOOLEAN DEFAULT true,
    created_at      TIMESTAMPTZ DEFAULT NOW()
);
```

### 9.6 Migrations-Mapping für Übersetzungen

| Alt-System | Neu-System |
|-----------|-----------|
| tblTextKey.intTxtID | translations.entity_id + entity_type |
| tblTextDetail.strText | translations.value |
| tblTextDetail.intLanguageID = 1 | language_code = 'de' |
| tblTextDetail.intLanguageID = 2 | language_code = 'fr' |
| tblTextDetail.intLanguageID = 3 | language_code = 'it' |
| tblTextDetail.intLanguageID = 4 | language_code = 'en' |
| tblTextBlock / tblTextBlockGroup | text_blocks / text_block_groups |

---

## 10. Integrations-Architektur

### 10.1 Übersicht

```mermaid
graph TB
    subgraph HeliosV2[Helios ERP V2]
        INT_HUB[Integration Hub]
        Q_OUT[Outbound Queue]
        Q_IN[Inbound Queue]
    end

    subgraph ExternalSystems[Externe Systeme]
        ABA[Abacus Buchhaltung<br/>Rechnungen, Mitarbeiter]
        ABX[ABEX Adresssystem<br/>Linked Server Views]
        WC[WinCard Adressen<br/>Linked Server Views]
        MOV[Movineo Mobile<br/>Aufträge, Lager]
        SMS_GW[SMS Gateway Swisscom<br/>Disposition]
        SCAN_HW[Scanner Hardware<br/>Barcode RFID]
        LL[List and Label<br/>Druckservice]
    end

    INT_HUB --> Q_OUT
    Q_IN --> INT_HUB

    Q_OUT -->|REST API| ABA
    Q_OUT -->|REST API| SMS_GW
    ABX -->|Sync Job| Q_IN
    WC -->|Sync Job| Q_IN
    MOV -->|REST API| Q_IN
    SCAN_HW -->|WebSocket| Q_IN
    INT_HUB -->|PDF Gen| LL
```

### 10.2 Abacus-Integration

**Altsystem:** Triggers auf tblAddress, tblAddressContact, tblCustomer schreiben direkt in `sbi1052_XSDISPO..trtAdressen` etc.

**Neues System:** Asynchrone Event-basierte Integration

```mermaid
sequenceDiagram
    participant HE as Helios ERP V2
    participant MQ as Message Queue
    participant AW as Abacus Worker
    participant AB as Abacus API

    HE->>MQ: InvoiceCreatedEvent
    MQ->>AW: Consume Event
    AW->>AW: Map to Abacus Format
    AW->>AB: POST /api/invoices
    AB-->>AW: 200 OK
    AW->>HE: Update Transfer Status

    Note over AW,AB: Retry mit Polly bei Fehler
    Note over AW,AB: Dead Letter Queue bei Dauerfehler
```

**Abacus-Transfers (aus Trigger-Analyse):**

| Trigger | Abacus-Tabelle | Neues Event |
|---------|---------------|-------------|
| utr_PROJ_InsUpdAddress | trtAdressen | AddressChangedEvent |
| utr_PROJ_InsUpdAddressContact | trtKontaktperson | ContactChangedEvent |
| utr_PROJ_InsUpdCustomer | trtDebitoren | CustomerChangedEvent |
| utr_EMPL_InsUpdEmployee | trtMitarbeiter | EmployeeChangedEvent |
| utr_PROJ_InsUpdInvoice | trtRechnungen | InvoiceChangedEvent |

### 10.3 ABEX/WinCard-Integration

**Altsystem:** Linked Server Views (`ABEX...ADRSTM`, `WinCard.dbo.Adressen`)

**Neues System:** Periodischer Sync-Job

```csharp
// Hangfire Recurring Job
[AutomaticRetry(Attempts = 3)]
public class AbexSyncJob : IRecurringJob
{
    public async Task Execute()
    {
        // 1. Adressen aus ABEX-API laden
        var abexAddresses = await _abexClient.GetAddresses(lastSyncDate);

        // 2. Mapping auf internes Format
        var mapped = abexAddresses.Select(MapToInternalAddress);

        // 3. Upsert in lokale Tabelle
        await _addressRepo.UpsertExternalAddresses(mapped);
    }
}
```

### 10.4 Movineo Mobile-Integration

**Altsystem:** Import-SPs wie `usp_SYST_MO_ImportOrder`, Export-Tabellen wie `xst_trtMOExportOrder`

**Neues System:** REST API mit Webhook-Callbacks

| Alt-SP | Neuer Endpunkt | Richtung |
|--------|---------------|----------|
| usp_SYST_MO_ImportOrder | POST /api/v1/integrations/movineo/orders | Inbound |
| usp_SYST_MO_ImportVehicle | POST /api/v1/integrations/movineo/vehicles | Inbound |
| usp_SYST_MO_ImportAddress | POST /api/v1/integrations/movineo/addresses | Inbound |
| xst_trtMOExportOrder | GET /api/v1/integrations/movineo/export/orders | Outbound |
| xst_trtMOExportInfo | GET /api/v1/integrations/movineo/export/info | Outbound |

### 10.5 SMS-Gateway Integration

**Altsystem:** `usp_SMS_*` SPs, `xst_trtSMSLog`, `xst_trtSMSLogDetail`

**Neues System:** Async via Message Queue

```csharp
public class SmsNotificationHandler : INotificationHandler<ResourceAssignedEvent>
{
    private readonly ISmsGateway _smsGateway;

    public async Task Handle(ResourceAssignedEvent notification)
    {
        var employee = await _employeeRepo.GetById(notification.EmployeeId);
        var message = BuildSmsMessage(notification);
        await _smsGateway.SendAsync(employee.PhoneNumber, message);
    }
}
```

### 10.6 Scanner/Barcode-Integration

**Altsystem:** `xst_trtScannerMove` (62K Einträge, 986 MB!)

**Neues System:** WebSocket-basierte Echtzeit-Kommunikation

```mermaid
graph LR
    SC[Scanner Hardware] -->|WebSocket| WS[WebSocket Server]
    WS -->|Parse Barcode| BL[Business Logic]
    BL -->|Warehouse Move| WM[Warehouse Module]
    BL -->|Serial No Track| IM[Item Module]
    WM -->|Event| UI[Frontend Update]
```

### 10.7 Dokument-Generierung

**Altsystem:** Word-Templates, List and Label Druckservice, `xst_PrintServiceQueue`

**Neues System:** QuestPDF für serverseitige PDF-Generierung

| Alt-Ansatz | Neu-Ansatz |
|-----------|-----------|
| Word COM Automation | QuestPDF Templates in C# |
| List and Label | QuestPDF + Browser Print |
| xst_PrintServiceQueue | Hangfire Background Jobs |
| Excel SPs (Esp_EXCEL_*) | ClosedXML oder NPOI |

---

## 11. Infrastruktur und Deployment

### 11.1 Container-Architektur

```mermaid
graph TB
    subgraph K8s[Kubernetes Cluster]
        subgraph AppPods[Application Pods]
            API1[Helios API Pod 1]
            API2[Helios API Pod 2]
            API3[Helios API Pod 3]
            WRK[Worker Pod<br/>Background Jobs]
        end

        subgraph DataPods[Data Pods]
            PG_P[(PostgreSQL Primary)]
            PG_R[(PostgreSQL Replica)]
            RD_M[(Redis Master)]
            RD_S[(Redis Slave)]
            MIO_P[(MinIO)]
        end

        subgraph InfraPods[Infrastructure]
            ING[Ingress Controller<br/>NGINX]
            MON[Monitoring<br/>Prometheus + Grafana]
            LOG[Logging<br/>Loki + Promtail]
            TRC[Tracing<br/>Jaeger]
        end
    end

    INET[Internet] --> ING
    ING --> API1
    ING --> API2
    ING --> API3
    API1 --> PG_P
    API2 --> PG_P
    API3 --> PG_P
    PG_P --> PG_R
    API1 --> RD_M
    RD_M --> RD_S
    WRK --> PG_P
    WRK --> MIO_P
```

### 11.2 Docker Compose — Entwicklungsumgebung

```yaml
# docker-compose.yml
services:
  api:
    build: ./src/Helios.Api
    ports:
      - "5000:8080"
    environment:
      - ConnectionStrings__Default=Host=postgres;Database=helios;...
      - Redis__Connection=redis:6379
      - MinIO__Endpoint=minio:9000
    depends_on:
      - postgres
      - redis
      - minio

  postgres:
    image: postgres:17
    ports:
      - "5432:5432"
    environment:
      POSTGRES_DB: helios
      POSTGRES_USER: helios
      POSTGRES_PASSWORD: dev_password
    volumes:
      - pgdata:/var/lib/postgresql/data

  redis:
    image: redis:8-alpine
    ports:
      - "6379:6379"

  minio:
    image: minio/minio
    ports:
      - "9000:9000"
      - "9001:9001"
    command: server /data --console-address ":9001"
    volumes:
      - miniodata:/data

  frontend:
    build: ./frontend
    ports:
      - "3000:3000"
    environment:
      - VITE_API_URL=http://localhost:5000

volumes:
  pgdata:
  miniodata:
```

### 11.3 CI/CD Pipeline

```mermaid
graph LR
    subgraph CI[Continuous Integration]
        GIT[Git Push] --> BUILD[Build + Compile]
        BUILD --> TEST[Unit Tests]
        TEST --> LINT[Lint + Format]
        LINT --> INT[Integration Tests]
        INT --> SEC[Security Scan]
        SEC --> IMG[Docker Image Build]
    end

    subgraph CD[Continuous Deployment]
        IMG --> REG[Container Registry]
        REG --> STG[Deploy Staging]
        STG --> E2E[E2E Tests]
        E2E --> PROD[Deploy Production]
    end
```

### 11.4 Hosting-Optionen Schweiz

| Option | Vorteile | Nachteile |
|--------|---------|-----------|
| **Azure Switzerland** | Managed Services, AKS | Kosten, Vendor Lock-in |
| **Exoscale** | Schweizer Anbieter, DSGVO | Weniger Managed Services |
| **Infomaniak** | Günstig, Schweizer Hosting | Kein Managed K8s |
| **On-Premise + K8s** | Volle Kontrolle | Wartungsaufwand |

**Empfehlung:** Hybrid-Ansatz — Azure Switzerland North für Managed Services (AKS, PostgreSQL Flexible Server) mit Option auf On-Premise-Migration.

### 11.5 Monitoring und Observability

| Aspekt | Technologie | Zweck |
|--------|-------------|-------|
| Metriken | Prometheus + Grafana | CPU, Memory, Request Rate |
| Logging | Serilog + Loki | Strukturierte Logs |
| Tracing | OpenTelemetry + Jaeger | Request Tracing |
| Health Checks | ASP.NET Health Checks | Liveness + Readiness |
| Alerting | Grafana Alerting | Benachrichtigungen |

---

## 12. Modul-Übersicht

### 12.1 Detaillierte Modul-Beschreibungen

#### Modul: Order Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Verwaltung aller Aufträge von Erstellung bis Abschluss |
| **Alt-SPs** | 95 Stored Procedures |
| **Kern-Entitäten** | Order, OrderTask, OrderTaskResource, OrderDetail, OrderCarrier, OrderAddress, OrderCalculation, OrderClaim |
| **Datenvolumen** | 157K Aufträge, 1.3M Positionen, 798K Ressourcen-Zuweisungen |
| **Spezial-Features** | Carrier-Management See/Luft/Land, BL-Nummern, AWB, Container, Nachkalkulation PostOrder, Reklamationen |
| **Abhängigkeiten** | Customer, Address, Warehouse, Item, Employee, Invoice |
| **Komplexität** | Sehr hoch |

#### Modul: Quotation Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Offertenerstellung mit Kalkulation und Konvertierung zu Aufträgen |
| **Alt-SPs** | Teil der 95 Order-SPs + eigene |
| **Kern-Entitäten** | Quotation, QuotationTask, QuotationDetail, QuotationCarrier, QuotationCalculation |
| **Datenvolumen** | 64K Offerten, 468K Positionen |
| **Spezial-Features** | Kalkulations-Templates, Word-Dokument-Generierung, Konvertierung zu Order |
| **Abhängigkeiten** | Customer, Address, Item |
| **Komplexität** | Hoch |

#### Modul: Customer Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | CRM mit Mietkonten und Kundengüter-Verwaltung |
| **Alt-SPs** | 32 Stored Procedures |
| **Kern-Entitäten** | Customer, RentAccount, RentAccountDetail, RentGoods, RentGoodsJournal |
| **Datenvolumen** | 35K Kunden, 125K Güter, 1.5M Journal-Einträge |
| **Spezial-Features** | OZL/ZFL Zollabwicklung, Versicherungswerte, Mietartikel-Abrechnung, Kundengüter-Tracking |
| **Abhängigkeiten** | Address, Warehouse, Item |
| **Komplexität** | Sehr hoch |

#### Modul: Warehouse Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | WMS mit hierarchischer Lagerstruktur und Bewegungsverfolgung |
| **Alt-SPs** | 55 Stored Procedures |
| **Kern-Entitäten** | Warehouse, Floor, Row, Bin, Rack, Mapping, Journal, Share, Inventory |
| **Datenvolumen** | 17 Lager, 1805 Mappings, 1.8M Journal-Einträge |
| **Spezial-Features** | Hierarchische Struktur, Barcode/RFID-Scanner, Inventur, Geteilte Lagerplätze |
| **Abhängigkeiten** | Item, Customer |
| **Komplexität** | Hoch |

#### Modul: Invoice Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Rechnungserstellung, Serienfakturierung, ESR/QR-Zahlungen |
| **Alt-SPs** | 36 Stored Procedures |
| **Kern-Entitäten** | Invoice, InvoiceDetail, InvoiceItemPeriod |
| **Datenvolumen** | 247K Rechnungen, 776K Positionen |
| **Spezial-Features** | Serienfakturierung für Mietartikel, ESR/QR-Referenzen, Abacus-Transfer, Kostenstellen |
| **Abhängigkeiten** | Customer, Order, Item, Finance |
| **Komplexität** | Hoch |

#### Modul: Item Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Artikelverwaltung mit Preislisten und Seriennummern-Tracking |
| **Alt-SPs** | 83 Stored Procedures |
| **Kern-Entitäten** | Item, ItemSerialNo, SerialNoJournal, ItemPrice, ItemCategory, ItemGroup |
| **Datenvolumen** | 832 Artikel, 100K Seriennummern, 3.1M Journal-Einträge |
| **Spezial-Features** | Lückenlose Seriennummern-Verfolgung, Mehrere Preislisten, Mietartikel |
| **Abhängigkeiten** | Warehouse |
| **Komplexität** | Mittel-Hoch |

#### Modul: Employee Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Personal- und Fahrzeugverwaltung inkl. Temporärpersonal |
| **Alt-SPs** | 25 Stored Procedures |
| **Kern-Entitäten** | Employee, EmployeeAddress, EmployeeLeave, Vehicle, VehicleLeave, TempResource |
| **Datenvolumen** | 1180 Mitarbeiter, 237 Fahrzeuge, 268K Abwesenheiten |
| **Spezial-Features** | Abacus-Sync, Lizenzen/Funktionen, Temporärpersonal-Gruppen |
| **Abhängigkeiten** | Address |
| **Komplexität** | Mittel |

#### Modul: Disposition

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Visuelle Ressourcenplanung mit Drag and Drop |
| **Alt-SPs** | 2 Stored Procedures (aber nutzt Order-SPs) |
| **Kern-Entitäten** | Schedule, ResourceAssignment |
| **Datenvolumen** | 7K Scheduling-Einträge |
| **Spezial-Features** | Drag and Drop UI, SMS-Benachrichtigung, Tages/Wochen-Ansicht |
| **Abhängigkeiten** | Order, Employee |
| **Komplexität** | Hoch (Frontend-lastig) |

#### Modul: Document Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | DMS mit Druckservice und Dokumentgenerierung |
| **Alt-SPs** | 22 Stored Procedures |
| **Kern-Entitäten** | Document, DocumentGroup, PrintJob, PrintServiceQueue |
| **Datenvolumen** | 233K Dokumente, 90K Druckaufträge |
| **Spezial-Features** | PDF-Generierung, Druckwarteschlange, Word-Templates Migration |
| **Abhängigkeiten** | Order, Quotation, Invoice |
| **Komplexität** | Mittel |

#### Modul: Project Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Projekt-Checklisten und Workflow-gesteuerter Auftragsprozess |
| **Kern-Entitäten** | Project, ProjectDetail, ProjectStep, Checklist, ChecklistItem |
| **Datenvolumen** | 69K Projekte, 3.2M Steps |
| **Spezial-Features** | Workflow-Steps, Checklisten-Templates |
| **Abhängigkeiten** | Order |
| **Komplexität** | Mittel |

#### Modul: Address Management

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Zentrale Adressverwaltung mit CRM-Journal |
| **Alt-SPs** | 19 Stored Procedures |
| **Kern-Entitäten** | Address, AddressContact, AddressJournal, AddressDocument |
| **Datenvolumen** | 70K Adressen, 14K Kontakte, 101K Journal |
| **Spezial-Features** | ABEX-Integration, WinCard-Integration, CRM-Journal, Kategorien |
| **Abhängigkeiten** | Keine (wird von vielen genutzt) |
| **Komplexität** | Mittel |

#### Modul: Finance Integration

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Schnittstelle zur Abacus-Buchhaltung |
| **Alt-SPs** | 17 Stored Procedures |
| **Kern-Entitäten** | LedgerAccount, BankAccount, TransactionLog, AbacusTransfer |
| **Datenvolumen** | 26 Sachkonten, 200K Transaktionslogs |
| **Spezial-Features** | Rechnungstransfer, Mitarbeiter-Sync, ESR/QR-Verarbeitung |
| **Abhängigkeiten** | Invoice, Employee |
| **Komplexität** | Mittel-Hoch |

#### Modul: System Administration

| Aspekt | Detail |
|--------|--------|
| **Beschreibung** | Benutzer-, Rollen- und Mandantenverwaltung |
| **Alt-SPs** | 67 Stored Procedures |
| **Kern-Entitäten** | User, Role, Permission, Company, Department, Branch, TypeMaster |
| **Datenvolumen** | 657 User, 23 Rollen, 476 Berechtigungen |
| **Spezial-Features** | Multi-Tenancy, Dashboard-Konfiguration, Benutzer-Stellvertretung |
| **Abhängigkeiten** | Keine (Shared Kernel) |
| **Komplexität** | Mittel |

---

## 13. Datenmigrations-Strategie

### 13.1 Übersicht

```mermaid
graph LR
    subgraph Source[Quellsystem]
        MSSQL[(SQL Server<br/>197 Tabellen<br/>39 Mio. Datensätze)]
    end

    subgraph Migration[Migrations-Pipeline]
        EXT[1. Extract<br/>SQL Server Export]
        TRF[2. Transform<br/>Schema-Mapping<br/>ID-Konvertierung<br/>Datenbereinigung]
        VAL[3. Validate<br/>Integritätsprüfung<br/>Zählervergleich]
        LOD[4. Load<br/>PostgreSQL Import]
    end

    subgraph Target[Zielsystem]
        PG[(PostgreSQL 17<br/>14 Schemas<br/>Normalisiert)]
    end

    MSSQL --> EXT --> TRF --> VAL --> LOD --> PG
```

### 13.2 Migrations-Phasen

**Phase 1: Schema-Migration**

- Erstellen aller PostgreSQL-Schemas und Tabellen via EF Core Migrations
- Erstellen aller Indizes und Constraints
- Erstellen der Row-Level Security Policies

**Phase 2: Stammdaten-Migration**

| Priorität | Tabellen | Datensätze |
|-----------|---------|-----------|
| 1 | Company, Department, Branch | ~100 |
| 2 | User, Role, RoleDetail | ~1200 |
| 3 | Country, Currency, VAT, TypeMaster | ~700 |
| 4 | Address, AddressContact | ~85K |
| 5 | Customer, CustomerGroup | ~35K |
| 6 | Item, ItemCategory, ItemGroup, ItemPrice | ~18K |
| 7 | Employee, EmployeeAddress, Vehicle | ~3K |
| 8 | Warehouse, Floor, Detail, Bin, Mapping | ~3.5K |

**Phase 3: Transaktionsdaten-Migration**

| Priorität | Tabellen | Datensätze |
|-----------|---------|-----------|
| 1 | Quotation + Details | ~830K |
| 2 | Order + Tasks + Resources + Details | ~4.5M |
| 3 | Invoice + Details | ~1M |
| 4 | Project + Details + Steps | ~3.5M |
| 5 | CustRentGoods + Journal | ~240K |
| 6 | CustRentAccount + Details + Journal | ~1.6M |

**Phase 4: Journal/Log-Migration**

| Priorität | Tabellen | Datensätze |
|-----------|---------|-----------|
| 1 | WarehouseJournal | 1.8M |
| 2 | ItemSerialNoJournal | 3.1M |
| 3 | CustRentAccountJournal | 1.5M |
| 4 | CustRentHistoryDetail | 5.2M |
| 5 | AddressJournal | 101K |

**Phase 5: Übersetzungs-Migration**

| Tabelle | Datensätze | Strategie |
|---------|-----------|-----------|
| tblTextKey | 2.97M | Auflösen in entity_type + entity_id |
| tblTextDetail | 6.35M | Mapping auf translations-Tabelle |

### 13.3 ID-Mapping-Strategie

```sql
-- Mapping-Tabelle für alte INT-IDs zu neuen UUIDs
CREATE TABLE migration.id_mapping (
    source_table    VARCHAR(100) NOT NULL,
    source_id       INT NOT NULL,
    target_table    VARCHAR(100) NOT NULL,
    target_id       UUID NOT NULL,
    migrated_at     TIMESTAMPTZ DEFAULT NOW(),
    PRIMARY KEY (source_table, source_id)
);

-- Beispiel: Alte Order-ID 12345 -> Neue UUID
INSERT INTO migration.id_mapping VALUES
    ('tblOrder', 12345, 'core_order.orders', 'a1b2c3d4-...');
```

### 13.4 Datenbereinigung

| Problem im Altsystem | Lösung bei Migration |
|---------------------|---------------------|
| 0 Foreign Keys | FK-Constraints im neuen Schema, Orphan-Records bereinigen |
| dbStatus = D (Soft Delete) | Migrieren als deleted_at Timestamp |
| NULL-Werte überall | Default-Werte setzen wo nötig |
| Inkonsistente Datentypen | Typ-Konvertierung mit Validierung |
| Doppelte Einträge | Deduplizierung vor Migration |
| intText1_tx_key Referenzen | Auflösen und in translations-Tabelle überführen |

### 13.5 Migrations-Tool

```
src/Helios.Migrator/
├── Program.cs                    # CLI Entry Point
├── Configuration/
│   └── MigrationConfig.cs        # Verbindungsstrings, Batch-Grössen
├── Extractors/                   # SQL Server Daten lesen
│   ├── OrderExtractor.cs
│   ├── CustomerExtractor.cs
│   └── ...
├── Transformers/                 # Daten transformieren
│   ├── OrderTransformer.cs
│   ├── TranslationTransformer.cs
│   └── ...
├── Loaders/                      # PostgreSQL Daten schreiben
│   ├── BulkLoader.cs
│   └── ...
├── Validators/                   # Daten validieren
│   ├── CountValidator.cs
│   ├── ReferenceValidator.cs
│   └── ...
└── IdMapping/
    └── IdMappingService.cs       # INT -> UUID Mapping
```

### 13.6 Rollback-Strategie

- Vollständiges Backup des Altsystems vor Migration
- Parallelbetrieb beider Systeme während Übergangsphase
- Bidirektionale Sync-Möglichkeit für kritische Daten
- Feature-Flags für schrittweise Umstellung

---

## 14. Phasenplan

### 14.1 Übersicht

```mermaid
gantt
    title Helios ERP V2 - Implementierungsplan
    dateFormat YYYY-MM
    axisFormat %Y-%m

    section Phase 0 - Foundation
    Projekt-Setup und Architektur     :p0a, 2026-09, 2026-10
    Shared Kernel und Auth            :p0b, 2026-10, 2026-11
    CI/CD Pipeline                    :p0c, 2026-10, 2026-11
    DB Schema und Migrations          :p0d, 2026-10, 2026-12

    section Phase 1 - Kern-Module
    System Administration             :p1a, 2026-11, 2027-01
    Address Management                :p1b, 2026-12, 2027-02
    Customer Management               :p1c, 2027-01, 2027-03
    Item Management                   :p1d, 2027-01, 2027-03

    section Phase 2 - Business-Module
    Quotation Management              :p2a, 2027-03, 2027-05
    Order Management                  :p2b, 2027-03, 2027-06
    Employee Management               :p2c, 2027-04, 2027-05

    section Phase 3 - Erweiterte Module
    Warehouse Management              :p3a, 2027-05, 2027-07
    Invoice Management                :p3b, 2027-06, 2027-08
    Project Management                :p3c, 2027-06, 2027-07

    section Phase 4 - Spezial-Features
    Disposition                       :p4a, 2027-07, 2027-09
    Document Management               :p4b, 2027-08, 2027-09
    Finance Integration               :p4c, 2027-08, 2027-10

    section Phase 5 - Migration und Go-Live
    Datenmigrations-Tool              :p5a, 2027-09, 2027-11
    Parallelbetrieb                   :p5b, 2027-10, 2027-12
    Go-Live                           :p5c, 2027-12, 2028-01
```

### 14.2 Phase 0 — Foundation

**Ziel:** Technische Basis schaffen

| Aufgabe | Beschreibung |
|---------|-------------|
| Projekt-Setup | Solution-Struktur, NuGet-Pakete, Coding Standards |
| Shared Kernel | Base Entities, Value Objects, Audit, Multi-Tenancy |
| Auth Module | JWT, Identity, Rollen, Berechtigungen |
| DB Schema | PostgreSQL Schemas, EF Core Konfiguration |
| CI/CD | GitHub Actions, Docker Build, Test Pipeline |
| Frontend Scaffold | React-Projekt, Router, i18n, API-Client |
| Dev Environment | Docker Compose, Seed Data |

### 14.3 Phase 1 — Kern-Module

**Ziel:** Grundlegende Stammdaten-Module

| Modul | Beschreibung | Abhängigkeiten |
|-------|-------------|----------------|
| System Admin | User, Rollen, Mandanten, TypeMaster | Shared Kernel |
| Address | Adressen, Kontakte, Journal | System Admin |
| Customer | Kunden, Mietkonten, Kundengüter | Address |
| Item | Artikel, Preise, Kategorien, Seriennummern | System Admin |

### 14.4 Phase 2 — Business-Module

**Ziel:** Kern-Geschäftsprozesse

| Modul | Beschreibung | Abhängigkeiten |
|-------|-------------|----------------|
| Quotation | Offerten, Kalkulationen, Dokumente | Customer, Address, Item |
| Order | Aufträge, Tasks, Ressourcen, Carrier | Quotation, Customer, Address |
| Employee | Mitarbeiter, Fahrzeuge, Temporärpersonal | Address |

### 14.5 Phase 3 — Erweiterte Module

**Ziel:** Lager, Rechnungen, Projekte

| Modul | Beschreibung | Abhängigkeiten |
|-------|-------------|----------------|
| Warehouse | WMS, Lagerstruktur, Bewegungen, Scanner | Item, Customer |
| Invoice | Rechnungen, Serienfakturierung, ESR/QR | Customer, Order, Item |
| Project | Projekte, Checklisten, Workflow-Steps | Order |

### 14.6 Phase 4 — Spezial-Features

**Ziel:** Komplexe Features und Integrationen

| Modul | Beschreibung | Abhängigkeiten |
|-------|-------------|----------------|
| Disposition | Drag and Drop Planung, SMS | Order, Employee |
| Document | DMS, PDF-Generierung, Druckservice | Order, Quotation, Invoice |
| Finance | Abacus-Integration, Buchhaltungstransfer | Invoice, Employee |

### 14.7 Phase 5 — Migration und Go-Live

**Ziel:** Datenmigration und Produktivbetrieb

| Aufgabe | Beschreibung |
|---------|-------------|
| Migrations-Tool | ETL-Pipeline für alle 197 Tabellen |
| Stammdaten-Migration | Company, User, Address, Customer, Item |
| Transaktionsdaten | Orders, Invoices, Warehouse Journals |
| Übersetzungen | 9.3 Mio. Einträge migrieren |
| Parallelbetrieb | Beide Systeme gleichzeitig, Datenvergleich |
| User Acceptance Test | Fachliche Abnahme durch Endbenutzer |
| Go-Live | Umstellung auf neues System |
| Hypercare | Intensiv-Support nach Go-Live |

---

## 15. Risiken und Mitigationen

### 15.1 Technische Risiken

| Risiko | Wahrscheinlichkeit | Auswirkung | Mitigation |
|--------|-------------------|-----------|-----------|
| Unvollständige SP-Analyse | Mittel | Hoch | Systematisches SP-Review, Fachexperten einbeziehen |
| Performance-Regression | Mittel | Hoch | Performance-Tests ab Phase 1, Benchmarks gegen Altsystem |
| Datenmigrations-Fehler | Hoch | Sehr hoch | Mehrfache Testmigrationen, automatisierte Validierung |
| Übersetzungs-Migration | Mittel | Mittel | Dediziertes Mapping-Tool, schrittweise Migration |
| Abacus-Integration | Mittel | Hoch | Frühzeitige API-Analyse, Sandbox-Umgebung |

### 15.2 Fachliche Risiken

| Risiko | Wahrscheinlichkeit | Auswirkung | Mitigation |
|--------|-------------------|-----------|-----------|
| Fehlende Business-Logik | Hoch | Sehr hoch | Enge Zusammenarbeit mit Fachexperten, SP-Code-Review |
| OZL/ZFL Zoll-Komplexität | Mittel | Hoch | Dedizierter Fachexperte für Zollabwicklung |
| Serienfakturierung | Mittel | Hoch | Detaillierte Analyse der Esp_EXCEL_* SPs |
| Carrier-Management | Niedrig | Mittel | Dokumentation der BL/AWB/Container-Logik |

### 15.3 Organisatorische Risiken

| Risiko | Wahrscheinlichkeit | Auswirkung | Mitigation |
|--------|-------------------|-----------|-----------|
| Wissensabfluss Altsystem | Hoch | Sehr hoch | Dokumentation, Knowledge Transfer Sessions |
| Benutzerakzeptanz | Mittel | Hoch | Frühes UI-Prototyping, User Feedback Loops |
| Parallelbetrieb-Aufwand | Mittel | Mittel | Klare Cutover-Strategie, Feature Flags |

---

## 16. Glossar

| Begriff | Beschreibung |
|---------|-------------|
| **ABEX** | Schweizer Adressverwaltungssystem, via Linked Server angebunden |
| **Abacus** | Schweizer Buchhaltungssoftware, Schnittstelle für Rechnungen und Mitarbeiter |
| **AWB** | Air Waybill — Luftfrachtbrief |
| **BL** | Bill of Lading — Konnossement / Seefrachtbrief |
| **Bounded Context** | DDD-Konzept: Abgegrenzter Fachbereich mit eigenem Modell |
| **CQRS** | Command Query Responsibility Segregation — Trennung von Lese- und Schreiboperationen |
| **CustRentGoods** | Kundengüter — eingelagerte Objekte (v.a. Kunstwerke) mit Versicherungswerten |
| **DDD** | Domain-Driven Design — Fachlich getriebene Softwarearchitektur |
| **ESR** | Einzahlungsschein mit Referenznummer (Schweizer Zahlungssystem, abgelöst durch QR) |
| **Modular Monolith** | Architekturstil: Ein Deployment-Artefakt mit klar getrennten Modulen |
| **Movineo** | Mobile App für Umzugsaufträge, Fahrzeuge und Lagerbewegungen |
| **OZL** | Offenes Zolllager — Zollrechtlicher Status für eingelagerte Waren |
| **PostOrder** | Nachkalkulation — Erfassung der tatsächlichen Aufwände nach Auftragsausführung |
| **QR-Rechnung** | Schweizer QR-Zahlungsstandard (Nachfolger ESR) |
| **RLS** | Row-Level Security — Datenbankebene Mandantentrennung |
| **SesamID** | Externe Kunden-ID aus dem Abacus-System |
| **Soft Delete** | Logisches Löschen durch Setzen eines Timestamps statt physischem DELETE |
| **TypeMaster** | Generische Stammdaten-Codes (Dropdown-Werte, Kategorien etc.) |
| **WinCard** | Alternatives Adressverwaltungssystem, via Linked Server angebunden |
| **WMS** | Warehouse Management System — Lagerverwaltungssystem |
| **ZFL** | Zollfreilager — Spezieller Zollstatus für Kunsttransport |

---

## Anhang A: SP-zu-API Mapping Zusammenfassung

| Geschäftsbereich | Anzahl SPs | Anzahl API-Endpunkte (geschätzt) | Modul |
|-----------------|-----------|--------------------------------|-------|
| Allgemein | 226 | ~40 | Shared + System |
| Aufträge | 95 | ~25 | Order + Quotation |
| Artikel/Produkte | 83 | ~15 | Item |
| System/Admin | 67 | ~20 | System Admin |
| Lager/Bestand | 55 | ~15 | Warehouse |
| Rechnungen/Faktura | 36 | ~15 | Invoice |
| Kunden | 32 | ~15 | Customer |
| Personal | 25 | ~10 | Employee |
| Dokumente | 22 | ~10 | Document |
| Adressen | 19 | ~10 | Address |
| Finanzen | 17 | ~8 | Finance |
| Texte/Sprachen | 11 | ~5 | i18n |
| Disposition | 2 | ~5 | Disposition |
| **Total** | **692** | **~193** | **12 Module** |

> Hinweis: Viele SPs im Altsystem sind Varianten (Get, Init, New, Save, Delete, LL_, Copy, etc.) die auf weniger REST-Endpunkte konsolidiert werden.

## Anhang B: Datenvolumen-Übersicht

| Kategorie | Tabellen | Datensätze | Grösse |
|-----------|---------|-----------|--------|
| Aufträge/Bestellungen | 26 | ~6.2M | ~2.4 GB |
| Texte/Übersetzungen | 17 | ~9.3M | ~4.9 GB |
| Buchungen/Journals | 4 | ~1.6M | ~375 MB |
| Artikel/Seriennummern | 16 | ~3.3M | ~745 MB |
| Lager | 15 | ~1.9M | ~580 MB |
| Rechnungen | 4 | ~1.1M | ~905 MB |
| Protokoll/Log | 10 | ~7.4M | ~1.4 GB |
| Kunden/Güter | 6 | ~250K | ~64 MB |
| Adressen | 9 | ~1.1M | ~286 MB |
| Personal | 13 | ~310K | ~128 MB |
| Sonstige | 60+ | ~5.5M | ~4.8 GB |
| **Total** | **197** | **~39M** | **~17 GB** |

---

*Dieses Dokument wird laufend aktualisiert und dient als Grundlage für die Implementierung des Helios ERP V2.*