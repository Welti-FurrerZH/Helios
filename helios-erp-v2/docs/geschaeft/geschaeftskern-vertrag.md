# Geschäftskern-Vertrag: Offerte, Dossier, Auftrag

Stand: 25.11.2026. Gemeinsamer Vertrag der drei Geschäftsmasken, nach deren Entwürfen
gleichzeitig gebaut wird. Grundlage: `docs/geschaeft/_auftrag-entwurf.md` und die Entscheide des
Koordinators vom 25.11.2026.

| Maske | Modul | Schema | Entität | Entwurf | Kürzel |
|---|---|---|---|---|---|
| Offerte | `Helios.Modules.Quotation` | `quotation` | `Offer` | `offerte-entwurf.md` | `OE` |
| Dossier | `Helios.Modules.Project` | `project` | `Dossier` | `dossier-entwurf.md` | `DE` |
| Auftrag | `Helios.Modules.Order` | `orders` | `OrderEntry` | `auftrag-entwurf.md` | `AE` |

**Rang.** Was zwei der drei Module betrifft, regelt dieser Vertrag; er geht den Entwürfen vor.
Was nur ein Modul betrifft, steht in dessen Entwurf. Die Entwürfe sind an den betroffenen Stellen
angepasst und verweisen hierher. Den Vertrag ändert nur der Koordinator.

**Kennzeichnung.** «Entscheid n» = verbindlicher Entscheid des Koordinators (n = 1 bis 9).
«Annahme» = nicht belegt, nach den Grundsätzen entschieden, bei der Abnahme zu bestätigen.
«neu» = in keinem Entwurf enthalten und hier ergänzt, weil sonst zwischen zwei Modulen eine Lücke
bliebe. Eine Fundstelle ohne Zusatz ist für diesen Vertrag gelesen; «nach OE/DE/AE x» heisst: aus
dem Entwurf übernommen, hier nicht erneut gelesen. Fehler des Originals sind aus dem Code gelesen
und nicht an Daten geprüft.

**Kürzel der Fundstellen** (relativ zum Projektstamm `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `QM`, `OM`, `CM`, `PM` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsQuotationManager.cs`, `xsOrderManager.cs`, `xsCalculationManager.cs`, `xsProjectManager.cs` |
| `FU` | `decompiled/XS2/XS2/Utility/FinanceUtil.cs` |
| `XQ`, `XP`, `XO` | `output/sys/XS_SYS_V250_Welti/contexts/Quotation.resolved.xml`, `Project.resolved.xml`, `Order.resolved.xml` |
| `SP/`, `TBL/`, `FN/` | `output/db/XS_ERP_V250_Welti/sql/procedures/`, `…/tables/`, `…/functions/` |
| `H/` | `helios-erp-v2/` |
| `Reg.` | `H/docs/abweichungen-vom-original.md` |

Inhalt: 1 Mechanik · 2 Schnittstellen · 3 Gemeinsame Datentypen · 4 Rechenkern · 5 Vorarbeiten ·
6 Reihenfolge des Baus · 7 Aufgelöste Widersprüche · 8 Annahmen und offene Punkte.

---

## 1. Mechanik zwischen Modulen

### 1.1 Grundregeln (Entscheid 1)

| Nr. | Regel |
|---|---|
| M-1 | Kein Modul verweist auf ein anderes (keine `ProjectReference` zwischen `H/src/Modules/*`). Über Modulgrenzen gehen nur `Guid`, Zahlen, Texte, Daten und Typen aus `Helios.Shared`. |
| M-2 | **Port.** Was ein Modul von einem anderen braucht, beschreibt es als Schnittstelle mit eigenen, neutralen Datensätzen in `Helios.Modules.<Modul>.Application/Common/Ports/` (Namensraum `Helios.Modules.<Modul>.Application.Common.Ports`). Eine Datei je Port, benannt nach dem Port ohne das führende `I`; sie enthält Schnittstelle, Datensätze und Ersatz-Umsetzung. Die Datei gehört dem Paket, das der Entwurf für den Port nennt; kein anderes Paket ändert sie. |
| M-3 | **Angebot.** Was ein Modul anderen bietet, sind öffentliche Abfragen und Befehle seiner Anwendungsschicht (`IQuery<T>`, `ICommand`, `ICommand<T>` aus `Helios.Shared.Application.Messaging`). Abschnitt 2 nennt sie abschliessend. |
| M-4 | **Adapter.** Die Umsetzung eines Ports liegt im Host unter `H/src/Helios.Api/Integration/<Aufrufer>/<Ordner>/<Port ohne I>Adapter.cs` und spricht das andere Modul nur über MediatR (`ISender`) an. Nur der Host kennt beide Seiten. Ein Adapter enthält keine Fachregel: er übersetzt Datensätze und reicht `Result`-Fehler unverändert durch. |
| M-5 | **Ersatz-Umsetzung.** Jeder Port hat im eigenen Modul eine Umsetzung `Unavailable<Port ohne I>` (gleiche Datei), eingetragen mit `TryAddScoped` in der `DependencyInjection.cs` des Moduls. Jeder Port zwischen den drei Modulen trägt `bool IsAvailable { get; }` (Ersatz `false`, Adapter `true`). Das Verhalten steht je Port in 2.5; es lässt die Maske benutzbar. |
| M-6 | **Registrierung.** `H/src/Helios.Api/Integration/IntegrationRegistration.cs` mit `public static IServiceCollection AddHeliosIntegration(this IServiceCollection services, IConfiguration configuration)`; `Program.cs` ruft sie nach allen `Add…Infrastructure(…)` auf. Adapter werden mit `services.Replace(ServiceDescriptor.Scoped<IPort, Adapter>())` eingetragen; die Reihenfolge der Registrierung spielt damit keine Rolle. Die Datei ist gemeinsam: jedes Paket nennt seine Zeilen im Bericht, eingetragen wird bei der Zusammenführung. |
| M-7 | **Fähigkeiten.** Jede der drei Masken hat eine Abfrage `Get…Capabilities` (2.2 bis 2.4), die die `IsAvailable` ihrer Ports meldet. Die Oberfläche blendet aus, was nicht verfügbar ist. |
| M-8 | **Oberfläche.** Auswahllisten lädt die Oberfläche über die API der anderen Maske; Sprünge zwischen Masken laufen über den Rahmen (2.8). Ein Port ist nur nötig, wo der Server selbst das andere Modul braucht. |
| M-9 | **Rechte.** Abfragen für Kurzangaben verlangen nur eine Anmeldung und tragen nichts Heikles (keine Beträge, keine Kalkulation). `GetOfferSnapshot` verlangt `quotation.offers.view`. Befehle mit Route verlangen das Recht ihres Moduls: wer im Dossier einen Auftrag anlegt, kopiert, verschiebt oder löscht, braucht das Recht des Dossiers **und** das des Auftrags (Annahme; im Original genügt das Recht der Dossier-Maske, nach DE 8.3). Folgebefehle ohne Route (`MarkOfferOrdered`, `ReleaseOfferOrder`, `AssignOfferCustomer`) verlangen nur eine Anmeldung: sie sind die Folge eines bereits geprüften Befehls und nur über `ISender` erreichbar. |
| M-10 | **Fehler «nicht verfügbar».** `IntegrationErrors.Unavailable("<port>")` (Abschnitt 3): Code `ErrorCodes.BusinessRule.ResourceUnavailable`, Regelname `integration.<port>.unavailable`. |

### 1.2 Schreibaufrufe über Modulgrenzen

Es gibt keine gemeinsame Transaktion. `UnitOfWorkBehavior` speichert nach jedem erfolgreichen Befehl
alle Kontexte nacheinander
(`H/src/Helios.Shared/Helios.Shared.Application/Behaviors/UnitOfWorkBehavior.cs:63-66`). Ein Befehl,
den ein Adapter über `ISender` schickt, durchläuft dieselbe Klammer und speichert dabei **auch die
offenen Änderungen des aufrufenden Moduls**. Daraus folgen feste Regeln:

| Nr. | Regel |
|---|---|
| S-1 | Reihenfolge im Handler: (a) prüfen und über Ports lesen, (b) fremder Schreibaufruf, (c) eigene Änderungen. Vor (b) liegen keine eigenen Änderungen offen. |
| S-2 | Ausnahme «Nachmeldung» (`MarkOrderedAsync`, `ReleaseOrderedAsync`, `AssignCustomerAsync`): eigene Änderungen zuerst, die Nachmeldung ist der letzte Schritt des Handlers. Gelingt sie, sind damit auch die eigenen Änderungen gespeichert. Scheitert sie, gilt der eigene Befehl trotzdem (Warnung im Protokoll, ohne Inhalte); der Abgleich S-5 holt sie nach. |
| S-3 | Jeder Befehl, den ein anderes Modul aufruft, ist wiederholbar: derselbe Aufruf ein zweites Mal ändert nichts und meldet Erfolg. |
| S-4 | Je Beziehung führt genau ein Modul die Wahrheit (1.4). Das andere führt höchstens eine abgeleitete Zeile und kommt mit einer fehlenden oder überzähligen zurecht. |
| S-5 | Abgleich: `ReconcileQuotationLinks` (Auftrag, 2.4) meldet der Offerte täglich und auf Verlangen alle Aufträge mit Offerte nach. Die Auftragsliste des Dossiers wird bei jeder Anzeige aus der Wahrheit des Auftrags gebildet (P-3); ein eigener Abgleich ist dort nicht nötig. |
| S-6 | Scheitert Schritt (c) nach gelungenem (b), bleibt die fremde Änderung bestehen. Das ist zulässig, weil S-4 den Zustand lesbar hält: Ein Auftrag mit `DossierId`, aber ohne Verknüpfung, erscheint im Dossier als «ohne Checkliste»; `EnsureDossierOrderLink` trägt die Checkliste nach und hängt eine in einem anderen Dossier liegende Verknüpfung samt Schritten um. |

### 1.3 Orte und Namen

| Was | Ort |
|---|---|
| Ports und Ersatz-Umsetzungen | `H/src/Modules/Helios.Modules.<Modul>/Helios.Modules.<Modul>.Application/Common/Ports/` |
| Angebote der Offerte | `…Quotation.Application/OfferHandover/` (OE Paket 7) |
| Angebote des Dossiers | `…Project.Application/DossierIntegration/` (Kurzangaben, DE Paket 4), `…/DossierOrders/` (Aufträge im Dossier, DE Paket 3), `…/Dossiers/` (Auswahl, DE Paket 1) |
| Angebote des Auftrags | `…Order.Application/Orders/` (AE Paket 3) |
| Adapter Auftrag → Offerte, Dossier | `H/src/Helios.Api/Integration/Order/Orders/` |
| Adapter Dossier → Offerte, Auftrag | `H/src/Helios.Api/Integration/Project/Business/` (Kunde, Sparte, Benutzer bleiben in `…/Project/Core/`, DE Paket 1) |
| Adapter Offerte → Dossier | `H/src/Helios.Api/Integration/Quotation/OfferHandover/` |
| Registrierung | `H/src/Helios.Api/Integration/IntegrationRegistration.cs` |
| Tests der Adapter | `H/tests/Helios.Api.Tests/Integration/<Aufrufer>/` (mit einer Attrappe für `ISender`) |
| Gemeinsame Datentypen | `H/src/Helios.Shared/Helios.Shared.Application/Business/` (Abschnitt 3) |
| Rechenkern | `H/src/Helios.Shared/Helios.Shared.Domain/Pricing/` (Abschnitt 4) |

### 1.4 Wer führt was (S-4)

| Beziehung | Wahrheit | Abgeleitet | Folge |
|---|---|---|---|
| Auftrag liegt in Dossier | `OrderEntry.DossierId` (Auftrag) | `DossierOrder` (Dossier): Checkliste und Schritte des Auftrags | Das Dossier zeigt alle Aufträge mit seiner Id. Fehlt `DossierOrder`: «ohne Checkliste». Ein `DossierOrder` ohne lebenden Auftrag wird nicht gezeigt. |
| Auftrag entstand aus Offerte | `OrderEntry.QuotationId` (Auftrag) | `OfferOrderLink`, Status 15, `OrderedAt` (Offerte) | `MarkOfferOrdered`, `ReleaseOfferOrder`; Abgleich S-5 |
| Dossier führt Offerte | `Dossier.QuotationId` (Dossier), höchstens eine (Entscheid 6) | – (die Offerte speichert keinen Verweis auf ein Dossier) | Die Offerte fragt über P-8. |
| Unterauftrag | `OrderEntry.ParentOrderId` (Auftrag) | – | Das Dossier bildet den Baum aus den Kurzangaben. |
| Zustand des Dossiers | Dossier, berechnet aus «Aktiv» und Abschlussdatum (DE 3.5) | – | Der Auftrag fragt über P-2 und speichert nichts davon (Entscheid 2). |
| Status der Offerte | Offerte | – | Als Folge setzt ihn nur `MarkOfferOrdered` (Entscheid 5). |

### 1.5 Durchgehendes Beispiel: «Auftrag hinzufügen» in einem Dossier mit Offerte

Der Port des Auftrags, seine Ersatz-Umsetzung, der Adapter im Host und die Registrierung:

```csharp
// H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Application/Common/Ports/QuotationHandoverSource.cs   (AE Paket 1)
namespace Helios.Modules.Order.Application.Common.Ports;

public interface IQuotationHandoverSource
{
    bool IsAvailable { get; }
    Task<Result<QuotationHandover>> GetAsync(Guid quotationId, CancellationToken cancellationToken);
    Task<Result> MarkOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken);
    Task<Result> ReleaseOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken);
}

public sealed class UnavailableQuotationHandoverSource : IQuotationHandoverSource
{
    public bool IsAvailable => false;
    public Task<Result<QuotationHandover>> GetAsync(Guid quotationId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<QuotationHandover>(IntegrationErrors.Unavailable("quotation_handover")));
    public Task<Result> MarkOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());                       // nichts zu melden
    public Task<Result> ReleaseOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());
}

// H/src/Helios.Api/Integration/Order/Orders/QuotationHandoverSourceAdapter.cs   (Welle 3, Paket V3-A)
internal sealed class QuotationHandoverSourceAdapter(ISender sender) : IQuotationHandoverSource
{
    public bool IsAvailable => true;

    public async Task<Result<QuotationHandover>> GetAsync(Guid quotationId, CancellationToken cancellationToken)
    {
        var snapshot = await sender.Send(new GetOfferSnapshot(quotationId), cancellationToken);
        return snapshot.IsFailed
            ? Result.Fail<QuotationHandover>(snapshot.Errors)
            : Result.Ok(QuotationHandoverMapping.FromSnapshot(snapshot.Value));     // Zuordnung nach 2.7
    }

    public Task<Result> MarkOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken) =>
        sender.Send(new MarkOfferOrdered(quotationId, orderId), cancellationToken);

    public Task<Result> ReleaseOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken) =>
        sender.Send(new ReleaseOfferOrder(quotationId, orderId), cancellationToken);
}

// H/src/Helios.Api/Integration/IntegrationRegistration.cs
services.Replace(ServiceDescriptor.Scoped<IQuotationHandoverSource, QuotationHandoverSourceAdapter>());
```

Ablauf von `POST api/v1/project/dossiers/{id}/orders` (Befehl `AddOrderToDossier(DossierId, ChecklistId)`):

| Schritt | Wer | Was | Gespeichert |
|---|---|---|---|
| 1 | Dossier | prüft Recht, Sperre (DE R-24), Kunde nicht gesperrt, Checkliste (DE R-11); liest nur | nichts |
| 2 | Dossier → P-3 | `IDossierOrderGateway.CreateAsync(dossierId, dossier.QuotationId)`; der Adapter schickt `CreateOrder(DossierId, QuotationId, null, null, null)` | – |
| 3 | Auftrag → P-2 | `IDossierDirectory.GetAsync` (Adapter: `GetDossierSummaries`): Vorgaben und Zustand des Dossiers | – |
| 4 | Auftrag → P-1 | `IQuotationHandoverSource.GetAsync` (Adapter: `GetOfferSnapshot`); der Auftrag legt Kopf, Etappen, Adressen, Positionen (Beträge unverändert), Verkehrsträger und Kalkulationszeilen an, Nummer aus seinem Zähler, Summen über `PriceCalculator.Summarize` | noch offen |
| 5 | Auftrag → P-1 | letzter Schritt: `MarkOrderedAsync` (S-2); `MarkOfferOrdered` setzt Status 15, `OrderedAt` und `OfferOrderLink` | Klammer von `MarkOfferOrdered`: Offerte **und** der neue Auftrag |
| 6 | Auftrag | `CreateOrder` liefert die Id | Klammer von `CreateOrder`: nichts mehr offen |
| 7 | Dossier | `DossierOrder.Create`, Schritte der Auftrags-Checkliste (`IDossierStepService.ResetAsync`) | Klammer von `AddOrderToDossier` |

Fehlerfälle: Scheitert der Auftrag vor Schritt 5 (Offerte gelöscht, Dossier gesperrt, kein Recht),
ist nichts entstanden; die Meldung des Auftrags geht unverändert an den Benutzer. Scheitert
`MarkOfferOrdered`, entsteht der Auftrag trotzdem (S-2), und der Abgleich zieht den Status der
Offerte nach. Scheitert Schritt 7, besteht der Auftrag mit `DossierId`; das Dossier zeigt ihn «ohne
Checkliste» (S-6).

Solange ein Gegenstück fehlt: Ohne Adapter für P-3 meldet `GetDossierCapabilities.Orders = false`,
und die Auftragsleiste ist ausgeblendet. Ohne Adapter für P-1 lehnt `CreateOrder` eine
`QuotationId` ab; ohne Adapter für P-6 nimmt `CreateDossier` keine `QuotationId` an. Jede Maske
bleibt für sich benutzbar.

---

## 2. Schnittstellen zwischen Offerte, Dossier und Auftrag

### 2.1 Regeln für Kurzangaben (Entscheid 4)

| Nr. | Regel |
|---|---|
| K-1 | **Kurzangabe** heisst ein Datensatz, den ein Modul einem anderen Modul auf dem Server liefert. Er trägt Ids und eigene Felder: keine Namen von Kunde, Adresse, Benutzer, Bereich oder Sparte aus fremden Modulen, keine Beträge. |
| K-2 | Braucht ein Modul für **seine eigene API-Antwort** einen fremden Namen (Kunde in der Auftragsliste des Dossiers, Empfänger in der Trefferliste der Offerte), holt es ihn über einen eigenen Port. Dessen Adapter ruft die Auswahlabfrage des zuständigen Moduls **einmal je Antwort mit allen Ids** (`ListCustomerOptionsByIds`, `ListAddressOptionsByIds`, `ListUserOptions`, `ListDepartmentOptions(IncludeDeleted: true)`; Abschnitt 5), nie je Zeile. |
| K-3 | Gespeicherte Anzeigekopien (Dossier: `CustomerName`, `CustomerNumber`, `QuotationNumber`; DE 3.2) dienen nur der eigenen Liste und Suche. In Kurzangaben stehen sie nicht. |
| K-4 | Jede Kurzangabe trägt `IsDeleted`. Gelöschte Datensätze werden geliefert, nicht verschwiegen; was der Aufrufer nicht erhält, gibt es nicht. |
| K-5 | Die drei Zuständigen heissen zwischen Modulen `ResponsibleUserId` (Sachbearbeiter), `ConsultantUserId` (Berater/Vermittler), `SalesUserId` (Verkäufer): Datensatz `BusinessResponsibles` (Abschnitt 3). Im Modul dürfen die Felder anders heissen (Offerte `ClerkUserId`; Auftrag `ExternalUserId`, `AccountManagerUserId`). |
| K-6 | Abfragen mit mehreren Ids nehmen höchstens 200 Ids; der Adapter teilt grössere Mengen auf. |

### 2.2 Was die Offerte anbietet

Ordner `…Quotation.Application/OfferHandover/` (OE Paket 7). Routen unter `api/v1/quotation/offers`.

| Name und Signatur | Recht | Route | Aufrufer | Inhalt |
|---|---|---|---|---|
| `GetOfferSnapshot(Guid Id) : IQuery<OfferSnapshotDto>` | `quotation.offers.view` | `GET {id}/snapshot` | P-1 | Vollständiger Stand zum Kopieren (2.6). Kalkulationszeilen mit `CostSource` ≠ 0 werden beim Lesen neu gerechnet, gespeichert wird nichts. Gelöschte Offerte: `NotFoundError`. |
| `MarkOfferOrdered(Guid OfferId, Guid OrderId) : ICommand` | Anmeldung | keine | P-1 | Status 15, `OrderedAt` (nur beim ersten Mal), `OfferOrderLink(OfferId, OrderId)`, Journal `Ordered`. Wiederholbar. Einzige Stelle, die den Status als Folge setzt (Entscheid 5; Original: `SP/usp_ORDE_CopyQuotationToOrder.sql:476-479`). |
| `ReleaseOfferOrder(Guid OfferId, Guid OrderId) : ICommand` (neu) | Anmeldung | keine | P-1 | Löscht `OfferOrderLink`. War es die letzte, wird `OrderedAt` geleert; der Schreibschutz der Offerte endet. Der Status bleibt 15, bis der Benutzer ihn ändert (das Löschen eines Auftrags schreibt im Original nicht in die Offerte: `SP/usp_ORDE_DeleteOrder.sql:7`). Wiederholbar. |
| `GetOfferSummaries(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<OfferSummaryDto>>` | Anmeldung | `POST summaries` | P-6 | Kurzangaben (2.6); ersetzt `GetOfferSummary` aus OE 5.10. |
| `AssignOfferCustomer(Guid OfferId, Guid CustomerId) : ICommand` (neu) | Anmeldung | keine | P-7 | Setzt `CustomerId` nur, wenn das Feld leer und die Offerte nicht gelöscht ist; sonst ohne Wirkung. Gilt auch bei Schreibschutz (DE R-05a). |
| `SearchOfferOptions(string? Search, IReadOnlyList<int>? StatusNumbers, Guid? CustomerId, Guid? DepartmentId, Guid? BranchId, int Page, int PageSize) : IQuery<PagedResult<OfferOptionDto>>` | Anmeldung | `GET options` | Oberfläche Dossier («Offerte wählen») | Auswahlzeilen (2.6). Ohne `StatusNumbers` nur Status 1 (`XP:359`); wählbar sind im Dialog 1, 2, 10, 15, 30, 35, 40, 45 (`XP:829`, `:1042`). Sortiert nach Datum absteigend. `BranchId` ist gegenüber OE 5.10 neu (DE 6.9 G-6). |
| `GetOfferDossierProposal(Guid Id) : IQuery<OfferDossierProposalDto>` (neu) | Anmeldung | `GET {id}/dossier-proposal` | Oberfläche Dossier | Vorschlag für ein neues Dossier (DE R-05): Sparte, Kunde, Adressen, Titel, Zuständige, Datum der ersten Etappe (kleinste Etappennummer). |
| `GetOfferCapabilities : IQuery<OfferCapabilitiesDto>` (neu) | Anmeldung | `GET capabilities` | Oberfläche Offerte | `OfferCapabilitiesDto(bool Dossiers)`: `IsAvailable` von P-8. |

Die Offerte ruft den Auftrag auf dem Server nie auf. «Aufträge zu dieser Offerte» zeigt ihre
Oberfläche über die API des Auftrags (2.8).

**Löschen einer Offerte** (ergänzt OE 5.6): verweigert, wenn (a) ein `OfferOrderLink` besteht, (b)
sie Ursprung einer Nachfass-Kopie ist oder (c) ein nicht gelöschtes Dossier sie führt (P-8; neu).
Das Original prüft nichts davon (nach OE 5.6).

### 2.3 Was das Dossier anbietet

Routen unter `api/v1/project/dossiers`. Signaturen der Befehle und der übrigen Abfragen: DE 8.3.

| Name und Signatur | Recht | Route | Aufrufer | Inhalt |
|---|---|---|---|---|
| `GetDossierSummaries(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<DossierSummaryDto>>` | Anmeldung | `POST summaries` | P-2 | Kurzangaben mit Zustand (2.6, 2.9). Einzige Quelle des Auftrags für Vorgaben und Sperre; liefert auch inaktive und gelöschte Dossiers. |
| `FindDossiersByQuotation(Guid QuotationId) : IQuery<IReadOnlyList<DossierSummaryDto>>` | Anmeldung | `GET by-quotation/{quotationId}` | P-8; Oberflächen Offerte und Dossier | Nicht gelöschte Dossiers, die diese Offerte führen. Rückgabe gegenüber DE 8.3 geändert (dort `DossierOptionDto`). |
| `SearchDossierOptions(…)`, `GetDossierOption(Guid)` | Anmeldung | `GET options`, `GET options/{id}` | Oberflächen (Zieldossier, «Neu» in der Maske Auftrag) | Auswahlzeilen nach DE 8.3 (mit der eigenen Kundenkopie, K-3). |
| `GetDossierLockState(Guid DossierId)` | Anmeldung | `GET {id}/lock` | Oberflächen | Nach DE 8.3. Der Server des Auftrags benutzt P-2, nicht diese Abfrage. |
| `AddOrderToDossier(Guid DossierId, Guid ChecklistId) : ICommand<Guid>` | `project.dossiers.edit` | `POST {id}/orders` | Oberflächen Dossier und Auftrag | **Einziger Weg** zu einem neuen Auftrag in einem Dossier (2.8). Liefert die Id des Auftrags. |
| `CopyOrderInDossier(Guid DossierId, Guid SourceOrderId, Guid ChecklistId, bool AsSubOrder) : ICommand<Guid>` | `…edit` | `POST {id}/orders/{orderId}/copy` | Oberfläche | DE R-21 |
| `RemoveOrderFromDossier(Guid DossierId, Guid OrderId, uint ExpectedOrderVersion) : ICommand` | `…delete` | `DELETE {id}/orders/{orderId}?orderVersion=` | Oberfläche | DE R-22. `ExpectedOrderVersion` ist neu (DE 6.9 G-5): die Versionsmarke des Auftrags aus der Auftragsliste. |
| `TransferDossierOrders(Guid DossierId, IReadOnlyList<Guid> OrderIds, Guid TargetDossierId) : ICommand` | `…edit` und Kennzeichen «Auftragstransfer» | `POST {id}/orders/transfer` | Oberfläche | DE R-23 |
| `EnsureDossierOrderLink(Guid DossierId, Guid OrderId, Guid? ChecklistId) : ICommand<Guid>` | `…edit` | `PUT {id}/orders/{orderId}/checklist` | Oberfläche Dossier («Checkliste nachtragen», S-6) | Legt die Verknüpfung an oder hängt eine bestehende samt Schritten in dieses Dossier um; mit `ChecklistId` werden die Schritte neu angelegt (DE 6.5). Verlangt, dass der Auftrag laut P-3 in diesem Dossier liegt. |
| `GetDossierCapabilities : IQuery<DossierCapabilitiesDto>` | Anmeldung | `GET capabilities` | Oberfläche Dossier | DE 8.3 |

`RemoveDossierOrderLink` und `MoveDossierOrderLinks` (DE 6.5) ruft der Auftrag in diesem Vertrag
nicht auf: Anlegen, Kopieren, Verschieben und Löschen eines Auftrags in einem Dossier laufen immer
über die Befehle des Dossiers (2.8). Die beiden Befehle bleiben für die Lager-Schnittstellen und den
Mietartikel-Transfer vorgemerkt.

### 2.4 Was der Auftrag anbietet

Ordner `…Order.Application/Orders/` (AE Paket 3). Routen unter `api/v1/order/orders`.

| Name und Signatur | Recht | Route | Aufrufer | Inhalt |
|---|---|---|---|---|
| `CreateOrder(Guid? DossierId, Guid? QuotationId, Guid? CustomerId, Guid? DepartmentId, Guid? BranchId) : ICommand<Guid>` | `order.orders.edit` | `POST` | P-3; Oberfläche Auftrag nur, solange P-2 nicht verfügbar ist | Mit `DossierId`: Vorgaben (Bereich, Sparte, Debitor, Zuständige, Bestelldatum) und Sperre über P-2; `CustomerId`, `DepartmentId`, `BranchId` werden dann nicht beachtet. Mit `QuotationId`: Übergabe über P-1 nach 2.7. Ist P-2 verfügbar, ist `DossierId` Pflicht; das ersetzt den Schalter `Helios:Order:RequireDossier` (AE 5.1). |
| `CopyOrder(Guid Id, Guid TargetDepartmentId, Guid? TargetBranchId, bool AsSubOrder) : ICommand<Guid>` | `…edit` | `POST {id}/copy` | P-3 | AE 5.8. Das Dossier übergibt seinen Bereich und seine Sparte. Weicht der Bereich vom Quellauftrag ab, lehnt der Auftrag bis zur Antwort auf Reg. C-048 ab (`order.copy.other_department_not_supported`). |
| `DeleteOrder(Guid Id, uint ExpectedVersion) : ICommand` | `order.orders.delete` | `DELETE {id}` | P-3 | AE R-38. Trägt der Auftrag eine `QuotationId`, folgt als letzter Schritt `ReleaseOrderedAsync` (S-2; neu). Unteraufträge bleiben bestehen. |
| `MoveOrderToDossier(Guid Id, Guid DossierId) : ICommand<IReadOnlyList<Guid>>` | `…edit` | `POST {id}/move` | P-3 | Setzt `DossierId` des Auftrags und **aller** Unteraufträge (alle Ebenen; das Original nimmt eine Ebene mit: `SP/usp_ORDE_TransferOrder.sql:75-78`). Liefert die Ids der mitverschobenen Unteraufträge, ohne `Id` selbst (Entscheid 3). Prüft das Ziel über P-2 (vorhanden, nicht gesperrt). Wiederholbar. |
| `ListOrdersOfDossier(Guid DossierId) : IQuery<IReadOnlyList<OrderSummaryDto>>` | Anmeldung | `GET by-dossier/{dossierId}` | P-3 | Alle nicht gelöschten Aufträge mit dieser `DossierId`, samt Unteraufträgen (2.6). |
| `ListOrdersOfQuotation(Guid QuotationId) : IQuery<IReadOnlyList<OrderSummaryDto>>` | Anmeldung | `GET by-quotation/{quotationId}` | Oberfläche Offerte | Nicht gelöschte Aufträge mit dieser `QuotationId`. |
| `FindDossierIdsByOrderCriteria(OrderDossierCriteria Criteria, int Limit) : IQuery<IReadOnlyList<Guid>>` (neu) | Anmeldung | keine | P-4 | Ids der Dossiers mit mindestens einem nicht gelöschten Auftrag, der alle Kriterien erfüllt; höchstens `Limit` + 1 (2.6). |
| `GetDossierOrderFacts(Guid DossierId) : IQuery<DossierOrderFactsDto>` (neu) | Anmeldung | keine | P-5 | Anzahl nicht gelöschter Aufträge und spätestes «Datum von» ihrer nicht gelöschten Etappen (DE R-26; `SP/usp_PROJ_GetMaxDateForClosing.sql:45-64` nach DE). |
| `ReconcileQuotationLinks : ICommand<ReconcileQuotationLinksResult>` | `system.administrator` | `POST reconcile-quotation-links` | Hintergrunddienst täglich (V-09), Administrator | Für jeden nicht gelöschten Auftrag mit `QuotationId`: `MarkOrderedAsync`; für jeden in den letzten 30 Tagen gelöschten: `ReleaseOrderedAsync`. Ergebnis `(int Marked, int Released, int Failed)`. Ersetzt `SP/usp_SYST_JOB_UpdQuationStatusAfterTransfer.sql:21-25` (nach OE 5.10, AE 5.2). |
| `GetOrderCapabilities : IQuery<OrderCapabilitiesDto>` (neu) | Anmeldung | `GET capabilities` | Oberfläche Auftrag | `OrderCapabilitiesDto(bool Dossiers, bool Quotations)`: `IsAvailable` von P-2 und P-1. |

### 2.5 Die Ports

Jede Schnittstelle steht hier genau einmal. Alle Methoden nehmen zuletzt ein `CancellationToken`;
es ist unten weggelassen. Datensätze: 2.6.

| Nr. | Port, Datei, Paket | Aufrufer → Anbieter | Methoden | Adapter und was er aufruft | Ersatz-Umsetzung |
|---|---|---|---|---|---|
| P-1 | `IQuotationHandoverSource`, `…Order.Application/Common/Ports/QuotationHandoverSource.cs`, AE Paket 1 | Auftrag → Offerte | `GetAsync(Guid quotationId) : Task<Result<QuotationHandover>>` · `MarkOrderedAsync(Guid quotationId, Guid orderId) : Task<Result>` · `ReleaseOrderedAsync(Guid quotationId, Guid orderId) : Task<Result>` (neu) | `Integration/Order/Orders/QuotationHandoverSourceAdapter.cs`: `GetOfferSnapshot`, `MarkOfferOrdered`, `ReleaseOfferOrder` | `GetAsync`: Fehler `integration.quotation_handover.unavailable`, also lehnt `CreateOrder` eine `QuotationId` ab. Die beiden Meldungen: Erfolg ohne Wirkung. |
| P-2 | `IDossierDirectory`, `…Order.Application/Common/Ports/DossierDirectory.cs`, AE Paket 1 | Auftrag → Dossier | `GetAsync(Guid dossierId) : Task<DossierReference?>` · `GetManyAsync(IReadOnlyCollection<Guid> dossierIds) : Task<IReadOnlyList<DossierReference>>` (für Listen, K-2) | `Integration/Order/Orders/DossierDirectoryAdapter.cs`: `GetDossierSummaries` | `null` bzw. leere Liste. Folgen: keine Sperre aus dem Dossier (AE R-33 ruht), `CreateOrder` nur ohne `DossierId`, Listen ohne Dossier-Nummer. |
| P-3 | `IDossierOrderGateway`, `…Project.Application/Common/Ports/DossierOrderGateway.cs`, DE Paket 3 | Dossier → Auftrag | `ListAsync(Guid dossierId) : Task<Result<IReadOnlyList<DossierOrderSummary>>>` · `CreateAsync(Guid dossierId, Guid? quotationId) : Task<Result<Guid>>` · `CopyAsync(Guid sourceOrderId, Guid departmentId, Guid? branchId, bool asSubOrder) : Task<Result<Guid>>` · `DeleteAsync(Guid orderId, uint expectedVersion) : Task<Result>` · `MoveAsync(IReadOnlyCollection<Guid> orderIds, Guid targetDossierId) : Task<Result<IReadOnlyList<Guid>>>` (alle verschobenen Ids: gewählte und Unteraufträge) | `Integration/Project/Business/DossierOrderGatewayAdapter.cs`: `ListOrdersOfDossier`, `CreateOrder`, `CopyOrder`, `DeleteOrder`, `MoveOrderToDossier` (je gewähltem Auftrag einmal; bricht beim ersten Fehler ab) | `ListAsync`: leere Liste. Alle anderen: Fehler `integration.dossier_order_gateway.unavailable`. `GetDossierCapabilities.Orders = false`; die Auftragsleiste ist ausgeblendet. |
| P-4 | `IDossierRelatedSearch`, `…Project.Application/Common/Ports/DossierRelatedSearch.cs`, DE Paket 1 | Dossier → Auftrag (später auch Rechnung) | `FindDossierIdsAsync(DossierRelatedCriteria criteria, int limit) : Task<IReadOnlyList<Guid>>` | `Integration/Project/Business/DossierRelatedSearchAdapter.cs`: `FindDossierIdsByOrderCriteria`. Kriterien der Rechnung (Re.-Nr. von/bis) lehnt er bis zum Bau der Rechnung als Eingabefehler ab. | `IsAvailable = false`; `SearchDossiers` mit `Related` ist ein Eingabefehler, die Oberfläche zeigt die Felder nicht. |
| P-5 | `IDossierClosingFacts`, `…Project.Application/Common/Ports/DossierClosingFacts.cs`, DE Paket 4 | Dossier → Auftrag (später Rechnung, Mietkonto) | `GetAsync(Guid dossierId) : Task<DossierClosingFacts>` | `Integration/Project/Business/DossierClosingFactsAdapter.cs`: `GetDossierOrderFacts` füllt `LatestOrderTaskDate`, `OrderCount` und `OrdersKnown = true`; `InvoicesKnown` und `RentAccountKnown` bleiben `false`, bis jene Module gebaut sind. | Alles «unbekannt». Abschliessen lässt sich nur ein Dossier ohne Aufträge (DE 8.4, Paket 4). |
| P-6 | `IDossierQuotationReader`, `…Project.Application/Common/Ports/DossierQuotationReader.cs`, DE Paket 1 | Dossier → Offerte | `FindAsync(Guid quotationId) : Task<DossierQuotationInfo?>` | `Integration/Project/Business/DossierQuotationReaderAdapter.cs`: `GetOfferSummaries` | `null`; `CreateDossier` mit `QuotationId` ist ein Eingabefehler; «Offerte wählen» ist ausgeblendet. |
| P-7 | `IDossierQuotationWriter`, `…Project.Application/Common/Ports/DossierQuotationWriter.cs`, DE Paket 1 | Dossier → Offerte | `AssignCustomerAsync(Guid quotationId, Guid customerId) : Task<Result>` (Nachmeldung, S-2) | `Integration/Project/Business/DossierQuotationWriterAdapter.cs`: `AssignOfferCustomer` | Erfolg ohne Wirkung. |
| P-8 | `IOfferDossierDirectory` (neu), `…Quotation.Application/Common/Ports/OfferDossierDirectory.cs`, OE Paket 7 | Offerte → Dossier | `FindDossiersAsync(Guid offerId) : Task<IReadOnlyList<OfferDossierRef>>` | `Integration/Quotation/OfferHandover/OfferDossierDirectoryAdapter.cs`: `FindDossiersByQuotation` | Leere Liste; das Löschverbot wegen eines Dossiers ruht; `GetOfferCapabilities.Dossiers = false`. |

Ergänzende Regeln:

- **Auftragsliste des Dossiers** (`ListDossierOrders`): Das Dossier liest die Aufträge über
  `P-3.ListAsync` (Wahrheit) und legt seine `DossierOrder` (Checkliste) daneben. Kundennamen holt es
  über `IDossierCustomerReader.FindManyAsync(ids)` (K-2). Baum nach Auftragsnummer; Unteraufträge
  stehen unter ihrem übergeordneten Auftrag, und wenn dieser nicht in der Liste steht, auf oberster
  Ebene. `IsOrderMissing` gibt es nur noch für übernommene Verknüpfungen ohne `OrderId`.
- **Transfer:** Das Dossier prüft Quelle und Ziel selbst (DE R-23, R-24), ruft `P-3.MoveAsync` und
  hängt danach Verknüpfungen und Schritte aller gemeldeten Ids um (`IDossierStepService.MoveAsync`).
- **Offerte → Auftrag gibt es als Port nicht.** Die Offerte ruft den Auftrag nie auf.

### 2.6 Datensätze

Kurzschreibweise: Bei Datensätzen mit geschweiften Klammern ist jede Angabe eine `init`-Eigenschaft.
`BusinessResponsibles`: Abschnitt 3. `PriceLineKind`, `PriceAmounts`: Abschnitt 4.

```csharp
// Offerte – …Quotation.Application/OfferHandover/OfferHandoverDtos.cs
public sealed record OfferSummaryDto(Guid Id, string Number, int EditionNumber, string Title, DateOnly OfferDate, int StatusNumber,
    Guid DepartmentId, Guid? BranchId, Guid? CustomerId, Guid? AddressId, bool IsOrdered, bool IsDeleted);

/// Auswahlzeile für Oberflächen. AddresseeName löst die Offerte über ihren Port IOfferAddressBook gebündelt auf (K-2).
public sealed record OfferOptionDto(Guid Id, string Number, int EditionNumber, string Title, DateOnly OfferDate, int StatusNumber,
    Guid DepartmentId, Guid? BranchId, Guid? CustomerId, Guid? AddressId, string AddresseeName);

public sealed record OfferDossierProposalDto(Guid OfferId, string Number, string Title, Guid DepartmentId, Guid? BranchId,
    Guid? CustomerId, Guid? InvoiceAddressId, Guid? AddressId, BusinessResponsibles Responsibles, DateOnly? FirstStageDate);

public sealed record OfferSnapshotDto
{
    Guid OfferId; string Number; int EditionNumber; string Language /* de, fr, it, en */; DateOnly OfferDate; int StatusNumber;
    Guid DepartmentId; Guid? BranchId; string Title; string Reference;
    Guid? CustomerId; Guid? AddressId; Guid? ContactId; Guid? InvoiceAddressId; Guid? InvoiceContactId;
    Guid? BookingAgentAddressId; Guid? BookingAgentContactId; Guid? OriginAgentAddressId; Guid? OriginAgentContactId;
    Guid? DestinationAgentAddressId; Guid? DestinationAgentContactId;
    BusinessResponsibles Responsibles;
    DateOnly? FirstContactDate; bool IsSurveyRequired; DateOnly? SurveyDate;
    string ContactPerson1; string ContactPerson2; string ContactPhone1; string ContactPhone2; string ContactMobile; string ContactFax; string ContactEmail;
    TimeOnly? ReachableFrom; TimeOnly? ReachableTo; int ContactTypeNumber; int DeliveryTypeNumber; int PaymentTermNumber;
    Guid? PriceListId; Guid? CurrencyId; decimal ExchangeRate /* ohne Fremdwährung 1 */;
    bool IsFlatRate; decimal FlatTotal; decimal FlatTotalForeign; decimal DiscountPercent;
    string IntroText; string OurServicesText; string YourServicesText; string SpecialText; string RemarksText; string ClosingText; string FreightText; // formatiert
    string InternalNotes; string VolumeText; string ObjectText; Guid? CleaningCompanyAddressId; int CleaningStatusNumber;
    bool IsLegacySnapshot;                       // Beträge stammen aus der Übernahme und sind nicht neu gerechnet
    IReadOnlyList<OfferSnapshotStage> Stages; IReadOnlyList<OfferSnapshotCarrier> Carriers;
}
public sealed record OfferSnapshotStage(Guid StageId, int Number, string Name, string DescriptionText, bool IsOption,
    DateOnly? DateFrom, DateOnly? DateTo, TimeOnly? TimeFrom, TimeOnly? TimeTo, string DateTimeText,
    IReadOnlyList<OfferSnapshotAddress> Addresses, IReadOnlyList<OfferSnapshotPosition> Positions);
public sealed record OfferSnapshotAddress(int SortOrder, int TypeNumber, string CompanyName, string Name, string FirstName,
    string Street1, string Street2, string Zip, string City, Guid? CountryId, string Phone1, string Phone2, string Mobile,
    string Floor, string Distance, string Elevator, string Remarks);
public sealed record OfferSnapshotPosition(int SortOrder, PriceLineKind Kind, Guid ItemId, string ItemNumber, string ItemName, int UnitNumber,
    bool IsDiscountAllowed, bool IsFlatPrice, Guid? VatCodeId, decimal Quantity, decimal Period, decimal UnitPrice, decimal UnitPriceForeign,
    decimal DiscountPercent, PriceAmounts Home, PriceAmounts Foreign);          // Home.Discount1 = DiscountAmount der Offerte, Stufen 2–4 = 0
// OfferSnapshotCarrier: alle Felder von OfferCarrier nach OE 3.5 ohne ApprovedByUserId und ApprovedAt, dazu IReadOnlyList<OfferSnapshotCalculationLine> Lines.
// OfferSnapshotCalculationLine: alle Felder von OfferCalculationLine nach OE 3.5 ohne CarrierId; die Zuordnung zu Etappen wird nicht übergeben.
public sealed record OfferDossierRef(Guid DossierId, long? Number, bool IsLocked);        // Port P-8 (…Quotation.Application/Common/Ports)
```

```csharp
// Dossier – …Project.Application/DossierIntegration/DossierIntegrationDtos.cs
public sealed record DossierSummaryDto(Guid Id, long? Number, string Name1, string Name2, string Name3,
    Guid DepartmentId, Guid? BranchId, Guid? CustomerId, BusinessResponsibles Responsibles,
    DateOnly? OrderDate, Guid? QuotationId,
    bool IsActive, bool IsOpen, DateOnly? ClosingDate, bool IsLocked, bool IsDeleted);          // Zustand: 2.9

// Dossier – Ports (…Project.Application/Common/Ports)
public sealed record DossierQuotationInfo(Guid Id, string Number, Guid DepartmentId, Guid? BranchId, Guid? CustomerId, bool IsDeleted);
public sealed record DossierOrderSummary(Guid OrderId, int Number, string Title, int Status, Guid? CustomerId, Guid? ParentOrderId,
    Guid? QuotationId, uint Version, bool IsDeleted);
public sealed record DossierRelatedCriteria(int? OrderNumberFrom, int? OrderNumberTo, long? InvoiceNumberFrom, long? InvoiceNumberTo,
    string? OrderTitle, DateOnly? TaskDateFrom, DateOnly? TaskDateTo, string? CustomerReference, decimal? VolumeM3, int? CarrierType,
    string? EtsCity, string? EtaCity, string? LoadingCity, string? UnloadingCity);
public sealed record DossierClosingFacts(DateOnly? LatestOrderTaskDate, DateOnly? LatestInvoiceDate, bool HasOpenRentItems,
    int OrderCount, bool OrdersKnown, bool InvoicesKnown, bool RentAccountKnown);

// Auftrag – …Order.Application/Orders/OrderIntegrationDtos.cs
public sealed record OrderSummaryDto(Guid Id, int Number, string Title, int Status, DateOnly OrderDate, Guid DepartmentId, Guid? BranchId,
    Guid? CustomerId, Guid? DossierId, Guid? QuotationId, Guid? ParentOrderId, int TaskCount, uint Version, bool IsDeleted);
public sealed record OrderDossierCriteria(int? OrderNumberFrom, int? OrderNumberTo, string? OrderTitle, DateOnly? TaskDateFrom, DateOnly? TaskDateTo,
    string? CustomerReference, decimal? VolumeM3, int? CarrierType, string? EtsCity, string? EtaCity, string? LoadingCity, string? UnloadingCity);
public sealed record DossierOrderFactsDto(int OrderCount, DateOnly? LatestTaskDate);

// Auftrag – Port P-2 (…Order.Application/Common/Ports/DossierDirectory.cs)
public sealed record DossierReference(Guid Id, long? Number, Guid? CustomerId, Guid DepartmentId, Guid? BranchId,
    BusinessResponsibles Responsibles, DateOnly? OrderDate, Guid? QuotationId,
    bool IsActive, bool IsOpen, DateOnly? ClosingDate, bool IsDeleted)
{
    public bool IsLocked => !IsActive || !IsOpen;
}
// Auftrag – Port P-1: QuotationHandover nach AE 6.1, mit den Änderungen aus 2.7.
```

Gegenüber den Entwürfen geändert: `DossierOrderSummary` und `OrderSummaryDto` ohne Kundenname und
ohne Summe, dafür mit `CustomerId` und `Version`; Auftragsnummer überall `int` (AE 3.2; die
Dossiernummer braucht `long`); `DossierReference` ohne Abschlussart; `DossierRelatedCriteria` ohne
Abgangs- und Ankunftshafen (2.9); `NewOrderForDossier` (DE 6.4) entfällt.

### 2.7 Übergabe Offerte → Auftrag: Zuordnung der Felder

`QuotationHandoverMapping.FromSnapshot` im Adapter von P-1. Was hier nicht steht, heisst auf beiden
Seiten gleich oder steht in AE 6.1.

| Offerte (`OfferSnapshotDto`) | Auftrag (`QuotationHandover` → `OrderEntry`) | Regel |
|---|---|---|
| `OfferId`, `Number`, `EditionNumber` | `QuotationId`, `QuotationNumber`, `Version` (→ `QuotationVersion`) | |
| `Language` | `Language` (neu am Auftrag) | Die Texte kommen in der Sprache der Offerte; der Auftrag druckt in dieser Sprache. |
| `OfferDate` | – | `OrderDate` = Tag der Umwandlung (nach AE 5.2) |
| `CustomerId` | – | Debitor = Kunde des Dossiers (`SP/usp_ORDE_CopyQuotationToOrder.sql:385-400` nach OE 5.10); ohne Dossier der Kunde der Offerte |
| `AddressId`, `ContactId` | `CustomerAddressId`, `CustomerContactId` | |
| `InvoiceAddressId`, `InvoiceContactId` | `AccountAddressId`, `AccountContactId` | beide aus `intAcountAddrID/DID` |
| `Responsibles` | `ResponsibleUserId`, `ExternalUserId`, `AccountManagerUserId` | K-5 |
| `Reference`, `IsSurveyRequired` | `CustomerReference`, `IsVisitRequired` | |
| `ContactPerson1/2`, `ContactPhone1/2`, `ContactMobile`, `ContactFax`, `ContactEmail` | `Contact1/2`, `Phone1/2`, `Mobile`, `InternalCostCenter`, `Email` | `strContactFax` ist im Auftrag als «Int. KST» beschriftet (nach AE 3.2) |
| `VolumeText`, `ObjectText` | `Volume`, `ObjectDescription` | |
| `IntroText`, `OurServicesText`, `YourServicesText`, `SpecialText`, `RemarksText`, `ClosingText`, `FreightText` | `TextIntroduction`, `TextOurServices`, `TextYourServices`, `TextSpecial`, `TextRemarks`, `TextClosing`, `TextFreight` | formatiert, unverändert |
| `ExchangeRate` | `ExchangeRate` | übernommen, nicht neu gelesen; sonst änderte die erste Neuberechnung die Fremdwährungsbeträge |
| `DiscountPercent` | `DiscountPercent`; `Discount2Percent` bis `Discount4Percent` = 0 | die Offerte führt die Stufen 2–4 nicht (7, W-10) |
| – | `OrderTypeNumber` = 0, `ResponsiblePerson` = leer, `IsCashInvoice` = nein | Felder, die die Offerte nicht führt (OE 2.5) |

| Etappe: `TimeFrom`, `TimeTo`, `DescriptionText` | `CustomerTimeFrom`, `CustomerTimeTo`, `Description` | Depot-Zeiten leer, «In Disposition anzeigen» ja, Status 15 (nach AE 5.2); Optionen werden mitgenommen |
| Etappe: `DateFrom` leer | `DateFrom` = `OrderDate` | Annahme: der Auftrag verlangt ein Datum (AE 3.3) |
| Adresse: `TypeNumber`, `CompanyName`, `Street1`, `Street2` | `Kind`, `Company`, `Street`, `AddressLine2` | `PrintOnMaterialSlip` = nein |
| Position: `Kind` | `GroupTypeNumber`, `IsWarehouseRent` | `PriceLineKinds.ToGroupTypeNumber` (31 → 3 mit Lagermiete) |
| Position: `Period` | `Factor` | |
| Position: `ItemNumber`, `ItemName`, `UnitNumber`, `IsDiscountAllowed`, `IsFlatPrice`, `VatCodeId` | gleichnamige Momentaufnahmen | **aus der Offerte übernommen**, nicht neu aus dem Artikel gelesen (7, W-12); `VatCodeId` ist am Auftrag neu |
| Position: `Home`, `Foreign` (Beträge) | `NetAmount`, `Discount1Amount` bis `Discount4Amount`, `TotalAmount` und `…Foreign` | unverändert (`SP/usp_ORDE_CopyQuotationToOrder.sql:827-846` nach AE 2.4); Liefermenge 0, Status 15 |
| Verkehrsträger: `CollisCount` | `PieceCount` | |
| Verkehrsträger: `ChargeableWeightText`, `MotorVehicleText` | gleichnamig (im Auftrag bisher `PortOfDeparture`, `PortOfArrival`) | 2.9 |
| Verkehrsträger: `CostAmount`, `MarginPercent`, `MarginAmount`, `SalesAmount` | `Amount`, `ProfitPercent`, `ProfitAmount`, `SellAmount` | `ExtrasSalesAmount` und `VatAmount` speichert der Auftrag nicht; die Anzeige summiert sie aus den Zeilen. Die übrigen gesperrten Werte des Auftrags (AE 3.6) füllt nur die Übernahme der Altdaten. |
| Kalkulationszeile | `OrderCarrierCalculationLine` mit den Feldnamen der Offerte (OE 3.5) | nur lesbar; `TemplateLineId` wird mitgegeben |

Der Auftrag rechnet bei der Umwandlung keine Zeile neu: Er übernimmt die Zeilenbeträge und bildet
nur die Summen (`PriceCalculator.Summarize`, 4.2). Für Offerten mit `IsLegacySnapshot` gilt
dasselbe; erst eine spätere Änderung im Auftrag rechnet die betroffene Zeile neu.

**Dokumente.** Bei der Umwandlung wird nichts umgehängt (das Original wechselt die Dokumente von
Anwendung 78 auf 57: `SP/usp_ORDE_CopyQuotationToOrder.sql:1126-1131` nach OE 5.10). Die Offerte
behält ihre Dokumente; der Auftrag zeigt sie zusätzlich und nur lesend (AE N-09), sobald die
Dokumentablage gebaut ist (V-12). Besitzer-Schlüssel: Abschnitt 3.

### 2.8 Aufrufe aus der Oberfläche

Sprünge benutzen den Rahmen (V-04): `openScreen(screenKey, request?)`. Schlüssel der Masken:
`Quotation`, `Project`, `Order` (`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/menu.json:177-185`).

| In Maske | Aktion | Aufruf |
|---|---|---|
| Dossier | «Offerte wählen» (nur vor dem Aktivieren) | `GET quotation/offers/options` mit Bereich des Dossiers, Sparte, Status; danach `GET quotation/offers/{id}/dossier-proposal`. Kunde: `CustomerId` des Vorschlags, sonst `GET customer/customers/options?addressId=` zur Rechnungsadresse, sonst zur Adresse (DE R-05). |
| Dossier | Hinweis «Offerte steht bereits in Dossier …» | `GET project/dossiers/by-quotation/{quotationId}` (2.9) |
| Dossier | Schritt-Aktion «Offerte öffnen», «Auftrag öffnen»; Symbol «öffnen» in der Auftragsliste | `openScreen('Quotation', { recordId })` bzw. `openScreen('Order', { recordId })` |
| Dossier | Schritt-Aktionen 1000, 1001, 1002 | API des Auftrags für Papiere (AE 8.3, Paket 7). Welche Vorlage welches Papier ergibt, ist offen (Reg. C-045); bis dahin zeigt der Schritt die Aktion gesperrt mit «folgt». |
| Offerte | «Dossier anlegen» | `openScreen('Project', { action: 'newFromQuotation', payload: { quotationId } })`; angelegt wird mit `CreateDossier` (DE 6.5) |
| Offerte | «Dossiers und Aufträge zu dieser Offerte» | `GET project/dossiers/by-quotation/{id}`, `GET order/orders/by-quotation/{id}`; Sprung mit `openScreen` |
| Auftrag | «Neu» | Mit Dossier-Modul: Dialog mit Dossier (`GET project/dossiers/options`) und Auftrags-Checkliste (`GET project/checklists/options`: ohne «Projekt», Sparte des Dossiers), dann `POST project/dossiers/{id}/orders`. Ohne Dossier-Modul: `POST order/orders` mit Kunde und Bereich. |
| Auftrag | «zum Dossier», «zur Offerte» | `openScreen('Project', { recordId })`, `openScreen('Quotation', { recordId })` |
| Adresse | «Neue Offerte» zur Adresse | `openScreen('Quotation', { action: 'new', payload: { addressId } })` (OE 5.1) |
| Adress-Cockpit | «Neues Dossier» zum Kunden | `openScreen('Project', { action: 'newForCustomer', payload: { customerId } })` (DE 6.5) |

Kopieren, Verschieben und Löschen eines Auftrags, der in einem Dossier liegt, löst jede Oberfläche
über die Routen des Dossiers aus (2.3). Die Routen `POST`, `POST {id}/copy`, `POST {id}/move` und
`DELETE {id}` des Auftrags bleiben für die Zeit ohne Dossier-Modul und für Aufträge ohne Dossier.

### 2.9 Zustand, Status und Zuordnung

**Zustand des Dossiers (Entscheid 2).** Das Dossier speichert weder Status noch Abschlussart (DE
3.5, D-Dos-01, D-Dos-02). Der Auftrag fragt über P-2 nur dies:

| Angabe | Bedeutung | Bildung im Dossier |
|---|---|---|
| `IsActive` | «Aktiv» | Feld `IsActive` |
| `IsOpen` | offen | `ClosingDate` leer oder nicht vor heute (nach DE 3.5) |
| `ClosingDate` | Abschlussdatum, auch wenn es in der Zukunft liegt | Feld |
| `IsLocked` | nicht aktiv oder nicht offen | abgeleitet; dieselbe Regel in allen Masken (DE F-12, A-Dos-09) |

Regeln des Auftrags (ersetzen AE R-33): Bei `IsLocked` keine neue Etappe, kein Kopieren, keine
Serie, kein Löschen, kein Speichern (Original: nur bei Abschlussart 3 und Abschlussdatum vor heute,
`OM:589-604`). Ein Etappendatum nach `ClosingDate` wird abgelehnt (Original: Meldung und
Zurücksetzen auf das Abschlussdatum, `OM:735-753`). Folge für Altdaten: Dossiers mit Abschlussdatum,
aber anderer Abschlussart, sperren neu ihre Aufträge (Reg. C-046).

**Status der Offerte (Entscheid 5).**

- Das Dossier setzt keinen Status der Offerte. Im Original schreiben die Prozeduren und Trigger, die
  `tblQuotation` nennen, nur die Werte 15 (`SP/usp_ORDE_CopyQuotationToOrder.sql:477`) und 2
  (`SP/usp_QUOT_RECA_CopyQuotationWithRecalculation.sql:116`, `:140`) in `intOrderStatus`; die
  Dossier-Maske schreibt nur die Nummer der Offerte ins Dossier (`PM:1679`). 10 «Dossier eröffnet»
  ist der Wert des Dossiers selbst (DE 3.5).
- In der Offerte setzt niemand den Wert 10; er ist nicht wählbar und bleibt nur bei übernommenen
  Offerten stehen.
- 15 setzt als Folge allein `MarkOfferOrdered`; von Hand bleibt 15 wählbar (OE 3.6).

**Offerte und Dossier (Entscheid 6).**

- Ein Dossier trägt höchstens eine Offerte: `tblProject.intQuotationID` ist ein einzelnes Feld
  (`TBL/tblProject.sql:10`) und nur vor dem Aktivieren wählbar (`XP:764-766`).
- Dieselbe Offerte darf in mehreren Dossiers stehen, wie im Original: Der Auswahldialog lädt
  Offerten nach Bereich, Sparte und Status ohne Rücksicht auf vorhandene Dossiers (`XP:353-361`;
  `SP/usp_QUOT_GetQuotationList.sql` nennt `tblProject` nirgends), die Maske schreibt die Offerte
  ungeprüft ins Dossier (`PM:1679`), und auf `tblProject` liegt kein eindeutiger Index
  (`output/db/XS_ERP_V250_Welti/raw/indexes.json`: alle Einträge zu `tblProject` mit
  `is_unique: false`). Nachbau: zulässig; die Oberfläche des Dossiers zeigt beim Wählen die Nummern
  der Dossiers, die die Offerte schon führen. Gilt bis zur Antwort auf Reg. C-040.
- Jeder Auftrag, der in einem Dossier mit Offerte angelegt wird, ist eine Abschrift dieser Offerte,
  auch der zweite und dritte (`SP/usp_PROJ_InitNewProjectDetailStep.sql:113-125`; DE R-20).
  Mehrere Aufträge je Offerte sind zulässig; jede Umwandlung ruft `MarkOfferOrdered`.

**Zwei Felder mit irreführendem Namen.** `strPortOfDeparture` und `strPortOfArrival` des
Verkehrsträgers sind in beiden Masken mit «Chargeable weight(lbs)» und «Motor-Fahrzeug» beschriftet
(`XQ:2214-2217` nach OE 3.5; `XO:2724`, `:2726`, `:2741-2742`). Sie heissen in Offerte und Auftrag
`ChargeableWeightText` und `MotorVehicleText` (Muster Reg. A-027). Die Kriterien «Abgangshafen» und
«Ankunftshafen» der Dossier-Suche vergleichen genau diese Felder
(`SP/usp_PROJ_GetProjectList.sql:369-375`) und entfallen wie in der Offerte (OE 9.1).

---

## 3. Gemeinsame Datentypen (`Helios.Shared.Application/Business/`)

Namensraum `Helios.Shared.Application.Business`. Vier Dateien, mehr nicht (Entscheid 1). Datensätze,
die nur zwei Module verbinden, bleiben im Port des Aufrufers.

```csharp
// BusinessDocumentKind.cs – Nummern wie «Anwendung» und «Referenz» der Checklistenpunkte (DE 4.3)
public enum BusinessDocumentKind { Dossier = 1, Offer = 10, Order = 15, Invoice = 35 }

// BusinessResponsibles.cs – die drei Zuständigen (K-5)
public sealed record BusinessResponsibles(Guid? ResponsibleUserId, Guid? ConsultantUserId, Guid? SalesUserId);

// DocumentOwnerTypes.cs – Besitzer-Schlüssel der Dokumentablage (V-12; DE 6.6)
public static class DocumentOwnerTypes
{
    public const string Offer = "offer", Dossier = "dossier", Order = "order", OrderTask = "order-task";
}

// IntegrationErrors.cs – Fehler der Ersatz-Umsetzungen (M-10)
public static class IntegrationErrors
{
    public static BusinessRuleError Unavailable(string port);   // Code ResourceUnavailable, Regel integration.<port>.unavailable
}
```

| Typ | Offerte | Dossier | Auftrag |
|---|---|---|---|
| `BusinessDocumentKind` | Bezug in Journal und Sprüngen | Art und Bezug eines Schritts (`ChecklistStepActions`) | Bezug in Sprüngen |
| `BusinessResponsibles` | `OfferSnapshotDto`, `OfferDossierProposalDto` | `DossierSummaryDto` | `DossierReference`, `QuotationHandover` |
| `DocumentOwnerTypes` | Reiter «Dokumente» (alt Anwendung 78) | Reiter «Dokumente» (alt Schema-Tabelle 71) | Dokumente an Auftrag und Etappe (alt 57 und 64) |
| `IntegrationErrors` | P-8 | P-3 bis P-7 | P-1, P-2 |

Nicht gemeinsam, obwohl ähnlich: Statuswerte der Typgruppe 1092 (jedes Modul führt seine
Konstanten), Etappenadresse (nur Offerte und Auftrag; Übergabe nach 2.7).

---

## 4. Rechenkern `Helios.Shared.Domain.Pricing` (Entscheid 7)

### 4.1 Grundsätze

- Ort `H/src/Helios.Shared/Helios.Shared.Domain/Pricing/`, Tests
  `H/tests/Helios.Shared.Tests/Domain/Pricing/`. Reine Funktionen ohne Datenbank, Uhr und Benutzer.
- Offerte und Auftrag rechnen Zeile, Summe, Fremdwährung und MwSt. **nur** über diese Funktionen.
  Im Modul gibt es keine zweite Formel; `OfferRounding`, `OfferCalculator` (OE 8.2) und
  `OrderRounding`, `OrderLineCalculator`, `OrderTotalsCalculator` (AE 8.3) entfallen.
- Geld ist `decimal`. `R2` = kaufmännisch auf zwei Stellen, `R5` = kaufmännisch auf 5 Rappen
  (`MidpointRounding.AwayFromZero`). `R2` gilt je Zeile, `R5` nur für Summen und nur, wenn die
  Hauswährung CHF ist (Reg. C-005).
- Die beiden Annahmen des Entscheids 7 sind Schalter (`PricingOptions`). Der Host liest sie einmal
  aus `Helios:Pricing` und trägt `PricingOptions` als Singleton ein (V-03); kein Modul setzt sie
  selbst, damit Offerte und Auftrag nie verschieden rechnen.

### 4.2 Signaturen

```csharp
namespace Helios.Shared.Domain.Pricing;

public static class MoneyRounding
{
    public static decimal Round2(decimal value);               // R2
    public static decimal RoundToFiveCentimes(decimal value);  // R5 = Round(value × 20, 0) / 20
}

public static class CurrencyConversion
{
    public static decimal EffectiveRate(decimal rate);                   // rate > 0 ? rate : 1
    public static decimal ToForeign(decimal homeAmount, decimal rate);   // R2(home / EffectiveRate(rate))
    public static decimal ToHome(decimal foreignAmount, decimal rate);   // R2(foreign × EffectiveRate(rate))
}

/// Art einer Position. Werte = Art der Artikelgruppe; 31 = Miete mit Kennzeichen Lagermiete.
public enum PriceLineKind { Other = 0, Sales = 1, Service = 2, Rent = 3, Fee = 4, FlatNational = 6, FlatInternational = 7, WarehouseRent = 31 }

public static class PriceLineKinds
{
    public static PriceLineKind FromItemGroup(int groupTypeNumber, bool isWarehouseRent);  // 3 + Lagermiete → 31; 5, 8, 9, unbekannt → Other
    public static int ToGroupTypeNumber(PriceLineKind kind);                                // 31 → 3
    public static bool UsesFactor(PriceLineKind kind);                                      // Service, Rent, WarehouseRent
    public static IReadOnlyList<PriceLineKind> DisplayOrder { get; }                        // 2, 1, 3, 31, 4, 6, 7, 0
}

/// Schalter für die beiden Annahmen (Reg. C-038, C-039). Vorgabe = Verhalten des Originals.
public sealed record PricingOptions(bool OptionStagesCountInTotal = true, bool HeaderDiscountAppliesToFees = true);

public sealed record PriceHeader(
    decimal DiscountPercent,                 // Gesamtrabatt (Stufe 1)
    decimal Discount2Percent, decimal Discount3Percent, decimal Discount4Percent,   // Stufen 2–4; Offerte: 0
    decimal ExchangeRate,                    // voller Kurs: Wert einer Einheit Fremdwährung in Hauswährung; ≤ 0 gilt als 1
    bool RoundTotalsToFiveCentimes,          // Hauswährung ist CHF
    bool IsFlatRate, decimal FlatTotal, decimal FlatTotalForeign);

public sealed record PriceLine(
    Guid Key, PriceLineKind Kind, bool IsOptionStage,
    decimal Quantity, decimal Factor,        // Factor = Stunden bzw. Periode
    decimal UnitPrice, decimal UnitPriceForeign,
    decimal DiscountPercent, bool IsDiscountAllowed, bool IsFlatPrice, Guid? VatCodeId);

public sealed record PriceAmounts(decimal Net, decimal Discount1, decimal Discount2, decimal Discount3, decimal Discount4, decimal Total)
{
    public decimal Discount => Discount1 + Discount2 + Discount3 + Discount4;
    public static PriceAmounts Zero { get; }
}

public sealed record PriceLineResult(Guid Key, decimal EffectiveDiscountPercent, PriceAmounts Home, PriceAmounts Foreign);

/// TotalBeforeFiveCentimes = Home.Total vor der 5-Rappen-Rundung.
public sealed record PriceTotals(PriceAmounts Home, PriceAmounts Foreign, decimal TotalBeforeFiveCentimes);
public sealed record PriceKindTotal(PriceLineKind Kind, PriceAmounts Home, PriceAmounts Foreign);

public sealed record PriceCalculation(
    IReadOnlyList<PriceLineResult> Lines,
    PriceTotals Totals,                       // gilt für Abnehmer; bei Pauschal: Net 0, Rabatte 0, Total = FlatTotal
    PriceTotals LineTotals,                   // Summe der zählenden Zeilen, auch im Pauschal-Modus
    PriceTotals OptionTotals,                 // Zeilen optionaler Etappen, immer getrennt ausgewiesen
    IReadOnlyList<PriceKindTotal> KindTotals);// je Art über die zählenden Zeilen, in DisplayOrder
```

```csharp
public static class PriceLineCalculator
{
    public static decimal Factor(PriceLine line);                                                     // RK-2
    public static decimal EffectiveDiscountPercent(PriceHeader header, PriceLine line, PricingOptions options);   // RK-4
    public static PriceLineResult Calculate(PriceHeader header, PriceLine line, PricingOptions options);          // RK-3 bis RK-6
    /// Rabatt, den die Zeile trägt, nachdem der Gesamtrabatt von ≠ 0 auf 0 gesetzt wurde (RK-7).
    public static decimal DiscountPercentAfterHeaderDiscountCleared(PriceLine line);                  // berechtigt → 0, sonst unverändert
}

public static class PriceCalculator
{
    /// Rechnet alle Zeilen und die Summen.
    public static PriceCalculation Calculate(PriceHeader header, IReadOnlyList<PriceLine> lines, PricingOptions options);
    /// Bildet nur die Summen aus bereits vorhandenen Zeilenbeträgen (Umwandlung, Übernahme): rechnet keine Zeile neu.
    public static PriceCalculation Summarize(PriceHeader header, IReadOnlyList<(PriceLine Line, PriceLineResult Result)> lines, PricingOptions options);
    public static decimal FlatTotalToForeign(decimal flatTotal, decimal rate);                               // R2(flatTotal / k)
    public static decimal FlatTotalFromForeign(decimal flatTotalForeign, decimal rate, bool roundToFiveCentimes);   // R2(foreign × k), dann R5
}

public sealed record VatLine(Guid VatCodeId, decimal RatePercent, decimal BaseAmount, decimal VatAmount);

public sealed record VatCalculation(
    IReadOnlyList<VatLine> Lines, decimal VatAmount,
    decimal? TotalInclVat,                    // leer nur bei Pauschal ohne Positionen
    IReadOnlyList<Guid> VatCodesWithoutRate,  // am Stichtag kein Satz (Reg. A-022)
    int LinesWithoutVatCode);

public static class VatCalculator
{
    /// ratePercentByVatCode: Satz je MwSt.-Code am Stichtag; fehlender Schlüssel oder null = kein Satz.
    public static VatCalculation Calculate(PriceHeader header, PriceCalculation prices, IReadOnlyList<PriceLine> lines,
        IReadOnlyDictionary<Guid, decimal?> ratePercentByVatCode, PricingOptions options);            // RK-12
}
```

Der Stichtag ist keine Eingabe des Kerns: Das Modul holt die Sätze am Stichtag (Offerte `OfferDate`,
Auftrag `OrderDate`; Reg. C-037) mit einem Aufruf von `ListVatRatesOn(Date)` und übergibt sie.

### 4.3 Formeln

Bezeichner: `q` Menge, `h` Faktor, `p` Preis, `pf` Preis in Fremdwährung, `k` Kurs, `r` Rabatt der
Zeile, `P1` Gesamtrabatt, `P2` bis `P4` Rabattstufen 2–4. Die Routinen von Offerte und Auftrag sind
im Original bis auf die Namen der Steuerelemente gleich; beide Fundstellen stehen nebeneinander.

| Nr. | Regel | Original |
|---|---|---|
| RK-1 | `R2`, `R5` kaufmännisch. | Client rundet zur geraden Ziffer (`decimal.Round`: `QM:668`, `:847`; `OM:1378`; `FU:40-55`), die Datenbank kaufmännisch (`FN/udf_SYST_RoundAmountTo5.sql:18`). Berichtigt (Reg. B-007). |
| RK-2 | `f = h`, wenn die Art Dienstleistung, Miete oder Lagermiete ist und die Zeile nicht «Pauschalpreis» trägt; sonst `f = 1`. | `QM:808-822`, `OM:1539-1553` (Entscheid nach dem Raster der Art; Lagermiete liegt im Raster Miete) |
| RK-3 | `N = R2(q × f × p)`, `NF = R2(q × f × pf)`. | Formel wie RK-2. Gerundet wird im Original erst beim Speichern: die Spalten sind `decimal(18,2)` (`TBL/tblQuotationDetail.sql:16-27`; `tblOrderDetail` gleich, nach AE 2.4). |
| RK-4 | Wirksamer Rabatt `r*`: nicht rabattberechtigt → 0 · berechtigt und `P1 ≠ 0` → `P1`, auch bei Gebühren (Schalter `HeaderDiscountAppliesToFees = false`: Gebühren → 0) · berechtigt, `P1 = 0`, Gebühr → 0 · berechtigt, `P1 = 0`, übrige Arten → `r`. Gespeichert wird `r*` als Rabatt der Zeile. | Summenroutine schreibt `P1` in jede berechtigte Zeile, auch Gebühren: `QM:539-550`, `OM:1249-1255`. Zeilenroutine nimmt Gebühren aus: `QM:823`, `OM:1554`. Massgebend ist die Summenroutine, sie schreibt zuletzt (OE F-06, AE F-05). |
| RK-5 | `D1 = R2(N × r* / 100)`. Für k = 2, 3, 4: `Dk = R2((N − D1 − … − D(k−1)) × Pk / 100)`, wenn `Pk > 0`, sonst 0. Die Stufen 2–4 gelten für jede Zeile, auch für nicht rabattberechtigte. Fremdwährung gleich mit `NF`. | `QM:565-606`, `OM:1275-1316`. Fehler des Originals: der Rückfallwert von Rabatt 4 liest Rabatt 3 (`QM:517`, `OM:1226`); der Betrag der Stufe 4 wird nicht in die Zeile geschrieben, stattdessen der alte Zeilenwert addiert (`QM:593-601`, `OM:1303-1311`). Berichtigt (Reg. B-001, B-008). |
| RK-6 | `T = N − D1 − D2 − D3 − D4`, `TF` entsprechend. Die Zeile wird nie auf 5 Rappen gerundet. | `QM:607`, `OM:1317`; die 5-Rappen-Rundung der Zeile (`QM:845-848`) wird von dort überschrieben (Reg. B-001, B-003). |
| RK-7 | Wird `P1` von ≠ 0 auf 0 geändert, wird der Rabatt jeder berechtigten Zeile 0. Befehl des Moduls: erst `DiscountPercentAfterHeaderDiscountCleared` auf alle Zeilen, dann neu rechnen. | Bedingung `P1 ≠ 0 oder geändert`: `QM:541-544`, `OM:1251-1255` |

| RK-8 | Summen über die zählenden Zeilen (RK-9): `Net = Σ N`, `Discount1…4 = Σ D1…D4`, `TotalBeforeFiveCentimes = Σ T`; `Total = R5(Σ T)` bei `RoundTotalsToFiveCentimes`, sonst `Σ T`. Fremdwährung gleich, aber nie auf 5 Rappen. Summiert werden die **gerundeten** Zeilenwerte. | Summen und 5 Rappen: `QM:636-668`, `OM:1346-1378`. Der Client summiert ungerundete Zeilenwerte (`QM:552`, `OM:1262`), gespeichert sind gerundete; Druck und Nachfassen summieren die gespeicherten (`SP/usp_QUOT_WORD_InitQuotation.sql:1257-1267`, `SP/usp_QUOT_RECA_CopyQuotationWithRecalculation.sql:107-113`). Entscheid: gerundete Zeilen, damit die Zeilen eines Dokuments die Summe ergeben (7, W-09; Reg. B-010). |
| RK-9 | Zählende Zeilen: alle; mit `OptionStagesCountInTotal = false` nur Zeilen mit `IsOptionStage = false`. `OptionTotals` weist die Zeilen optionaler Etappen immer getrennt aus. | Die Maske zählt alle Positionen aller Etappen (`QM:526-535`, `OM:1235-1244`); der Druck führt Optionen getrennt (`SP/usp_QUOT_WORD_InitQuotation.sql:760`, `:790`, `:1030`). Annahme bis Reg. C-038. |
| RK-10 | Pauschal-Modus: `Totals` = Net 0, Rabatte 0, Total `FlatTotal`, in Fremdwährung `FlatTotalForeign`; `P1` wirkt nicht auf `FlatTotal`. Die Zeilen werden weiter gerechnet (`LineTotals`, `KindTotals`, `OptionTotals`). `FlatTotalToForeign = R2(FlatTotal / k)`; `FlatTotalFromForeign = R5(R2(FlatTotalForeign × k))`, `R5` nur bei CHF. | `QM:621-633` nach OE 4.4; `QM:1569-1572`, `:1583-1587`; `OM:2623-2641` |
| RK-11 | Fremdwährung: `k` ist der volle Kurs (Wert einer Einheit Fremdwährung in Hauswährung); `k ≤ 0` gilt als 1; ohne Fremdwährung ist `k = 1`, und die Fremdwährungsfelder tragen dieselben Werte wie die Hauswährung. `pf = R2(p / k)`; gibt der Benutzer `pf` ein, ist `p = R2(pf × k)`. Fremdwährungsbeträge der Zeile entstehen aus `pf` (RK-3), nicht aus Betrag geteilt durch Kurs. | `QM:745`, `:757`, `:762`; `OM:1468`, `:1488`; `FU:12-27`, `:40-55`. Kurs 1 ohne Währung: `QM:1037-1043`, `OM:1789`. Reg. A-047. |
| RK-12 | MwSt., nur in Hauswährung. Nicht pauschal: je MwSt.-Code `c` der zählenden Zeilen `Basis_c = Σ T`, `MwSt_c = R2(Basis_c × Satz_c / 100)`, `VatAmount = Σ MwSt_c`, `TotalInclVat = R5(LineTotals.TotalBeforeFiveCentimes + VatAmount)` (`R5` nur bei CHF). Zeilen ohne Code und Codes ohne Satz zählen zum Total, tragen keine MwSt. und werden gemeldet. Pauschal: `Basis'_c = R2(FlatTotal × Basis_c / Σ T)`; Zeilen ohne Code oder Satz bilden eine Gruppe ohne MwSt.; der Rundungsrest geht an die Gruppe mit der grössten Basis (bei Gleichstand höherer Satz, dann kleinere Id); `TotalInclVat = R5(FlatTotal + VatAmount)`; bei `Σ T ≤ 0` keine Zeilen und `TotalInclVat` leer (Annahme, OE 4.4). | Basis je Schlüssel und Satz aus den gespeicherten Zeilentotalen: `SP/usp_QUOT_WORD_InitQuotation.sql:1362-1372`; Betrag `:1398`; «Total in CHF» auf 5 Rappen `:1412-1419`; Satz am Drucktag `:1221`. Der Druck des Originals beachtet den Pauschalbetrag nicht (nach OE 4.4). Abweichung: Satz am Stichtag des Belegs (Reg. C-037). |
| RK-13 | Ohne Zeilen sind alle Summen 0. | Das Original behält den letzten Stand (nach OE F-08, AE R-14). |

Hinweis zu `R5`: Summen gerundeter Zeilen haben zwei Stellen und treffen nie genau die Mitte
zwischen zwei 5-Rappen-Stufen. Die Rundungsart (RK-1) entscheidet deshalb nur bei Werten mit drei
und mehr Stellen; getestet wird sie trotzdem (T-02).

### 4.4 Was die Module ergänzen

| Modul | Eigene Aufgabe |
|---|---|
| Offerte | Bildet `OfferPosition` auf `PriceLine` ab (Stufen 2–4 = 0), speichert Zeilenbeträge, `OfferTotals` und `OfferVatTotal`; Stichtag `OfferDate`; Vorgaben einer neuen Position (`OfferPositionDefaults`); Kalkulation je Verkehrsträger (`OfferCostCalculator`, OE 4.7) bleibt im Modul und benutzt `MoneyRounding` und `CurrencyConversion`. |
| Auftrag | Bildet `OrderPosition` über `PriceLineKinds.FromItemGroup` auf `PriceLine` ab, Stufen 2–4 aus dem Kopf; speichert Zeilenbeträge und `OrderTotals`; MwSt. nur beim Druck über `VatCalculator` mit dem `VatCodeId` der Position und dem Satz am `OrderDate`, gespeichert wird sie nicht; bei der Umwandlung `Summarize` statt `Calculate` (2.7). |
| beide | `RoundTotalsToFiveCentimes` = Hauswährung ist CHF; Kurs am Kopf gespeichert (`GetExchangeRate`, VA-2); RK-7 im Befehl, der den Gesamtrabatt ändert; neu rechnen nach jeder Änderung an Positionen, Währung, Kurs, Rabatten oder Pauschal-Modus. |

### 4.5 Testfälle (Pflicht)

Wo nichts anderes steht: `PricingOptions` mit den Vorgaben, Kurs 1, Hauswährung CHF, Zeile
rabattberechtigt, kein «Pauschalpreis», `P1` bis `P4` = 0. «roh» ist der Wert vor der Rundung.
Beispielsätze der MwSt.: A 8.1 %, B 2.6 %, C 3.8 %.

| Nr. | Gegenstand | Eingabe | Erwartet |
|---|---|---|---|
| T-01 | `Round2` | 10.005 · 10.015 · 10.0049 · −10.005 · 0.125 | 10.01 · 10.02 · 10.00 · −10.01 · 0.13 |
| T-02 | `RoundToFiveCentimes`, Mittelwerte | 10.025 · 10.075 · 1.025 · −10.025 | 10.05 · 10.10 · 1.05 · −10.05 (Original zur geraden Ziffer: 10.00 · 10.10 · 1.00 · −10.00) |
| T-03 | `RoundToFiveCentimes`, zwei Stellen | 1'234.57 · 1'234.58 · 0.02 · 0.03 · 736.79 | 1'234.55 · 1'234.60 · 0.00 · 0.05 · 736.80 |
| T-04 | `ToForeign`, `ToHome` | `ToForeign(100, 0.9345)` · `ToForeign(100, 0)` · `ToForeign(100, −1)` · `ToHome(107.01, 0.9345)` | 107.01 · 100.00 · 100.00 · 100.00 |
| T-05 | Zeile Dienstleistung | q 2, h 3.5, p 95, r 10 | f 3.5 · N 665.00 · D1 66.50 · T 598.50 |
| T-06 | wie T-05 mit «Pauschalpreis» | q 2, h 3.5, p 95, r 10 | f 1 · N 190.00 · D1 19.00 · T 171.00 |
| T-07 | Zeile Verkauf: Faktor zählt nicht | q 3, h 7, p 12.35, r 0 | f 1 · N 37.05 · T 37.05 |
| T-08 | Zeile Miete, `R2` je Zeile | q 1.5, h 2.25, p 33.33, r 10 | N 112.49 (roh 112.48875) · D1 11.25 · T 101.24 |
| T-09 | Rundungsgrenze der Zeile | Verkauf q 0.5, p 20.01, r 50 | N 10.01 (roh 10.005) · D1 5.01 (roh 5.005) · T 5.00 = N − D1 |
| T-10 | negative Menge | Verkauf q −0.5, p 20.01 | N −10.01 · T −10.01 |
| T-11 | Gebühr mit Zeilenrabatt | Gebühr q 1, p 200, r 10, `P1` 0 | r* 0 · T 200.00 |
| T-12 | Gebühr mit Gesamtrabatt | Gebühr q 1, p 200, `P1` 5 | r* 5 · D1 10.00 · T 190.00; mit `HeaderDiscountAppliesToFees = false`: r* 0 · T 200.00 |
| T-13 | nicht rabattberechtigt | Verkauf q 1, p 100, r 10, `P1` 5, nicht berechtigt | r* 0 · T 100.00 |
| T-14 | Gesamtrabatt geht vor | Verkauf q 1, p 100, r 10, `P1` 5 | r* 5 · D1 5.00 · T 95.00 |
| T-15 | Rabattstufen | Verkauf q 1, p 1000, `P1` 10, `P2` 5, `P3` 2, `P4` 1 | D1 100.00 · D2 45.00 · D3 17.10 · D4 8.38 (roh 8.379) · T 829.52; dieselbe Zeile nicht berechtigt: D1 0 · D2 50.00 · D3 19.00 · D4 9.31 · T 921.69 |
| T-16 | Fremdwährung aus `pf` | Verkauf q 7, p 100, k 0.9345, r 10 | pf 107.01 · N 700.00 · D1 70.00 · T 630.00 · NF 749.07 · DF 74.91 (roh 74.907) · TF 674.16 (nicht 700 / 0.9345 = 749.06) |
| T-17 | RK-7 | `DiscountPercentAfterHeaderDiscountCleared` für eine berechtigte Zeile mit r 5 · für eine nicht berechtigte mit r 0 | 0 · 0 |
| T-18 | Summen, Summen je Art | Zeilen T-05, T-07, T-08 | Net 814.54 · Discount1 77.75 · TotalBeforeFiveCentimes 736.79 · Total 736.80 · je Art: Dienstleistung 598.50, Verkauf 37.05, Miete 101.24 |
| T-19 | 5 Rappen nur bei CHF | Verkauf q 1, p 1'234.57; `RoundTotalsToFiveCentimes` nein · ja | Total 1'234.57 · 1'234.55 |
| T-20 | Optionen | feste Etappe T 1'000.00, optionale Etappe T 250.00 | Schalter an: Totals.Total 1'250.00, OptionTotals.Total 250.00 · Schalter aus: Totals.Total 1'000.00, OptionTotals.Total 250.00 |
| T-21 | Pauschal | `FlatTotal` 5'000, k 0.9345, Zeilen wie T-18 | Totals: Net 0, Rabatte 0, Total 5'000.00 · LineTotals.TotalBeforeFiveCentimes 736.79 · `FlatTotalToForeign` 5'350.45 · `FlatTotalFromForeign(5'350.45, 0.9345, ja)` 5'000.00 · `FlatTotalFromForeign(1'001, 0.9345, ja)` 935.45 (roh 935.4345), mit «nein» 935.43 |
| T-22 | ohne Zeilen | keine Zeilen, nicht pauschal | alle Summen 0 · VatAmount 0 · TotalInclVat 0 |
| T-23 | MwSt. je Code | T-05 und T-08 mit Code A, T-07 mit Code B | A: Basis 699.74, MwSt. 56.68 (roh 56.67894) · B: Basis 37.05, MwSt. 0.96 · VatAmount 57.64 · TotalInclVat 794.45 (roh 794.43) |
| T-24 | MwSt.-Code ohne Satz | T-05 mit Code A, T-07 mit einem Code ohne Satz am Stichtag | eine Zeile A: Basis 598.50, MwSt. 48.48 · `VatCodesWithoutRate` nennt den Code · TotalInclVat 684.05 (roh 684.03) |
| T-25 | MwSt. pauschal | `FlatTotal` 1'000; Zeilentotale A 600, B 200 | A: Basis 750.00, MwSt. 60.75 · B: Basis 250.00, MwSt. 6.50 · VatAmount 67.25 · TotalInclVat 1'067.25 |
| T-26 | MwSt. pauschal, Rundungsrest | `FlatTotal` 100; Zeilentotale A, B, C je 50 | Basen A 33.34 (Rest an den höchsten Satz), B 33.33, C 33.33 · MwSt. 2.70, 0.87, 1.27 · VatAmount 4.84 · TotalInclVat 104.85 (roh 104.84) |
| T-27 | MwSt. pauschal ohne Positionen | `FlatTotal` 1'000, keine Zeilen | keine MwSt.-Zeilen · VatAmount 0 · TotalInclVat leer |
| T-28 | `Summarize` rechnet keine Zeile neu | eine übernommene Zeile mit N 100.00, D1 9.99, T 90.01 (r 10) | Net 100.00 · Discount1 9.99 · TotalBeforeFiveCentimes 90.01 · Total 90.00; die Zeile bleibt, wie sie ist |
| T-29 | `PriceLineKinds` | `FromItemGroup(3, ja)` · `(3, nein)` · `(5, nein)` · `ToGroupTypeNumber(WarehouseRent)` | WarehouseRent · Rent · Other · 3 |
| T-30 | Gleichheit Offerte und Auftrag | dieselben Positionen über die Abbildung der Offerte und über die des Auftrags | gleiche `PriceCalculation`; Test in `H/tests/Helios.Api.Tests/Integration/` (Welle 3) |

---

## 5. Vorarbeiten (Entscheid 8)

Vorarbeiten werden einmal und zentral vergeben. Kein Paket der drei Masken baut sie selbst; wo ein
Entwurf sie einem Paket zuwies, gilt diese Liste. «Vor» nennt das erste Paket, das wartet.

**Bereits in Arbeit** (Signatur legt das jeweilige Paket fest; hier steht, was die drei Masken erwarten):

| Nr. | Was | Erwartet | Gebraucht von |
|---|---|---|---|
| VA-1 | Benutzer-Auswahl `ListUserOptions` (Systemverwaltung), nur Anmeldung | alle Benutzer in einem Aufruf, auf Wunsch mit gelöschten; je Benutzer `Id`, Anzeigename, Bereich, «Aussendienst», «Vermittler», «Kann Kunde sperren», «Auftragstransfer», abwesend, gesperrt, gelöscht, alte Nummer; dazu der einzelne Benutzer nach Id | alle drei (Zuständige, Bereich des Benutzers auf dem Server, Namen nach K-2); ersetzt `ListUsers` in OE 6.2, V-1 in DE 6.3 |
| VA-2 | Wechselkurs am Stichtag `GetExchangeRate` (Finanzen), nur Anmeldung | voller Kurs der am Stichtag gültigen Periode, Kennzeichen «keine gültige Periode», ISO-Code | Offerte, Auftrag; ersetzt `GetCurrency(Id, RateDate)` in OE 4.5 und die neue Abfrage `GetCurrencyRateOn` aus AE Paket 4 |
| VA-3 | Preisliste als echter Verweis an Firma, Bereich und Kunde; `GetCompanyPricingDefaults` | `PriceListId` (`Guid?`) statt `PriceListLegacyId`; Standardpreisliste der Firma | Offerte, Auftrag (Preisfindung); schliesst die Lücke aus OE 6.3 und AE 6.2 |
| VA-4 | Löschsperre für Artikel mit Preisen | – | Positionen von Offerte und Auftrag verweisen auf Artikel |

**Darüber hinaus nötig:**

| Nr. | Was | Signatur und Ort | Gebraucht von | Vor |
|---|---|---|---|---|
| V-01 | Rechenkern | Abschnitt 4; `H/src/Helios.Shared/Helios.Shared.Domain/Pricing/` (`MoneyRounding.cs`, `CurrencyConversion.cs`, `PriceLineKind.cs`, `PricingModels.cs`, `PriceLineCalculator.cs`, `PriceCalculator.cs`, `VatCalculator.cs`); Tests T-01 bis T-29 | Offerte, Auftrag; später Rechnung | OE Paket 2, AE Paket 4 |
| V-02 | Gemeinsame Datentypen | Abschnitt 3; `H/src/Helios.Shared/Helios.Shared.Application/Business/` | alle drei | allen Paketen 1 |
| V-03 | Integrationsgerüst im Host | `H/src/Helios.Api/Integration/IntegrationRegistration.cs` (`AddHeliosIntegration`, M-6), Aufruf in `Program.cs`; `PricingOptions` aus dem Abschnitt `Helios:Pricing` (`OptionStagesCountInTotal`, `HeaderDiscountAppliesToFees`) als Singleton; Ordner `H/tests/Helios.Api.Tests/Integration/` | alle drei (auch für ihre Adapter zu Stammdaten) | allen Paketen mit Adaptern |
| V-04 | Maske mit Datensatz öffnen (DE V-2) | `H/web/src/app/screenProps.ts`: `ScreenRequest { recordId?: string; action?: string; payload?: Record<string, unknown>; nonce: number }`; `ScreenProps` erhält `request?: ScreenRequest` und `openScreen?: (screenKey: string, request?: Omit<ScreenRequest, 'nonce'>) => void`. `Shell.tsx`: `openScreen(screenKey, request?)` öffnet oder aktiviert die Registerkarte und erhöht `nonce`. Die Maske wertet jede Anfrage genau einmal aus (je `nonce`) und fragt vorher nach, wenn sie ungespeicherte Eingaben trägt. Aktionen: 2.8. | alle drei, Adresse, Dashboard | den Oberflächen (OE Paket 1, DE Paket 5, AE Paket 5) |
| V-05 | Kunden und Adressen gebündelt nach Ids (K-2) | `ListCustomerOptionsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<CustomerOptionDto>>` in `…Customer.Application/Customers/CustomerOptionQueries.cs`, Route `POST api/v1/customer/customers/options/by-ids`; `ListAddressOptionsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<AddressOptionDto>>` in `…Address.Application/Addresses/AddressOptionQueries.cs`, Route `POST api/v1/address/addresses/options/by-ids`. Nur Anmeldung, höchstens 200 Ids, auch inaktive, gesperrte und gelöschte. | Listen aller drei Masken | DE Paket 3, OE Paket 1 (Trefferliste) |
| V-06 | Zählertabellen für Nummern (Entscheid 9) | Kein gemeinsamer Zähler: jedes Modul führt seine Tabelle im eigenen Schema nach dem Muster `AgencyResourceNumberAllocator` (eine Anweisung; neuer Stand = Grösstes aus «Zähler + 1» und «höchste vergebene Nummer des Kreises + 1»; nie `MAX + 1` allein). Offerte: `IOfferNumberAllocator.NextAsync(string? abbreviation, int year, ct) : Task<string>`, Tabelle `quotation.offer_number_counters`, Nummer = Bereichskürzel + Jahr + «-» + laufende Nummer ab 1001 (`SP/usp_QUOT_NO_GetQuotationNo.sql:34-48`). Dossier: `IDossierNumberAllocator.NextSerialAsync(long prefix, ct) : Task<int>`, Tabelle `project.dossier_number_counters` (DE 3.6). Auftrag: `IOrderNumberAllocator.NextAsync(int departmentNumber, ct) : Task<int>`, Tabelle `orders.order_number_counters`, Zähler je **Bereichsnummer** (`SP/usp_ORDE_NO_GetOrderNo.sql:32-44`; Reg. C-019 nennt das Kürzel, belegt ist die Nummer). `INumberSequenceGenerator` aus `Helios.Shared` hat keine Umsetzung und wird dafür nicht benutzt. | je Modul | gebaut im Paket 1 der Maske (Auftrag: Pakete 1 und 3) |
| V-07 | Frachteinheiten des Verkehrsträgers | `H/web/src/lib/freightUnits.ts`: `m3ToCuft`, `cuftToM3`, `cuftToWeightCuft`, `kgToLbs`, `lbsToKg`; Faktoren 0.0283, 6.5, 0.4536 (`QM:1622-1624`, `:1692-1694`, `:1802`; `OM:2676-2678`, `:2746-2748`). cu.ft. und Gewichte ganzzahlig, m³ auf eine Stelle (das Original rundet auch m³ auf ganze Zahlen, `QM:1700`; Abweichung nach AE 4.10). Der Server rechnet nicht nach. | Offerte, Auftrag (Reiter International) | OE Paket 3, AE Paket 7 |

| V-08 | Mailversand | `H/src/Helios.Shared/Helios.Shared.Application/Abstractions/IMailSender.cs`: `Task<Result> SendAsync(MailMessage message, CancellationToken ct)`; `MailMessage(string From, string? ReplyTo, IReadOnlyList<string> To, string Subject, string HtmlBody, IReadOnlyList<MailAttachment> Attachments)`; `MailAttachment(string FileName, string ContentType, byte[] Content)`. Umsetzung (SMTP) in `Helios.Shared.Infrastructure/Mail/`; Zugangsdaten nur im Geheimnisspeicher, nie im Protokoll (Reg. A-035). In der Entwicklung eine Umsetzung, die nur festhält, dass gesendet würde. | Offerte (Mail, Nachfassen); später Agenturbestellung | OE Paket 5 |
| V-09 | Mandant und Systembenutzer für Hintergrunddienste | Heute folgt der Mandant dem angemeldeten Benutzer (`H/src/Helios.Shared/Helios.Shared.Infrastructure/DependencyInjection.cs:43`; `…SystemAdmin.Application/Identity/Abstractions.cs:188`); ausserhalb einer Anfrage gibt es beides nicht, und die Abfragen der Module verlangen eine Anmeldung. Neu `IBackgroundRunner` in `Helios.Shared.Application/Abstractions/`: `Task RunForEachTenantAsync(string jobName, IReadOnlyCollection<string> permissions, Func<IServiceProvider, CancellationToken, Task> work, CancellationToken ct)`. Je Mandant ein eigener Scope mit gesetztem Mandanten und einem Systembenutzer (`UserName = "system:<jobName>"`, angemeldet, genau die genannten Rechte). Umsetzung im Host unter `H/src/Helios.Api/Background/`. | Nachfassen der Offerte (`OfferFollowUpWorker`), täglicher `ReconcileQuotationLinks` des Auftrags; später Abacus | OE Paket 5 (Nachfassen), Welle 3 |
| V-10 | Textblock-Auswahl mit Suche und Sprache; formatiertes Einfügen im Editor | Modul Dokumente (Auswahl); `H/web/src/components/richtext/` nach `docs/druck/formatierte-texte.md` | Offerte, Auftrag (Kopftexte) | hält nichts auf: bis dahin wird der Textblock angehängt (OE 6.3) |
| V-11 | Drucklayout (Briefkopf) und Vorschau | Modul Dokumente, `docs/druck/druckgrundlage.md` Abschnitt 4 | Druck der Offerte, Papiere des Auftrags | hält nichts auf: bis dahin ohne Briefkopf |
| V-12 | Dokumentablage mit Dateispeicher | Umsetzung von `IFileStorage`; Ablage im Modul Dokumente mit Besitzer `(OwnerType, OwnerId)` (Abschnitt 3); Bauteil `DocumentArchivePanel({ ownerType, ownerId, readOnly })`; `IDocumentArchive.StoreAsync(…)`; Zugriff prüft die Ablage beim Besitzer über einen eigenen Port (DE 6.6) | alle drei (Reiter «Dokumente»); Unterschriftsbilder und Ablage versandter PDF der Offerte | Welle 4; bis dahin blenden die Masken den Reiter aus |
| V-13 | Menükatalog und Masken-Register | `MenuCatalog.cs`: `["Quotation"] = "quotation.offers"`, `["Project"] = "project.dossiers"`, `["Order"] = "order.orders"`; `screens.tsx`: `OffersPage`, `DossiersPage`, `OrderPage` | alle drei | Zusammenführung der Welle, in der die Maske zum ersten Mal benutzbar ist |
| V-14 | Verwendung einer Währung (Reg. C-004) | Finanzen fragt vor dem Löschen einer Währung über einen eigenen Port. Die Offerte bietet `IsCurrencyUsed(Guid CurrencyId) : IQuery<bool>` (OE 5.6); der Auftrag bietet dieselbe Abfrage (neu, AE Paket 3). | Finanzen | nach Welle 2 |

Für alle neuen Masken gilt ausserdem (Entscheid 9): Bausteine aus `H/web/src/components/ui/` nach
`docs/gestaltung/gestaltungsgrundlage.md`, formatierte Texte über `H/web/src/components/richtext/`,
Druck über `docs/druck/druckgrundlage.md`. Keine Maske baut eigene Ersatzteile dafür.

Reihenfolge der Vorarbeiten: zuerst V-01 bis V-05 und VA-1 bis VA-3 (Welle 0); V-07 vor den
Oberflächen der Welle 2; V-08 und V-09 vor dem Paket «Mail und Nachfassen»; V-14 nach Welle 2;
V-10 bis V-12 können jederzeit folgen.

---

## 6. Reihenfolge des Baus über alle drei Masken

Pakete: `O1` bis `O7` = Offerte (OE 8), `D1` bis `D7` = Dossier (DE 8.1), `A1` bis `A8` = Auftrag
(AE 8.1), `V-…` = Vorarbeiten (Abschnitt 5), `V3-…` = Verbund (nur in diesem Vertrag). Innerhalb einer
Welle arbeiten alle Pakete gleichzeitig gegen die Signaturen der Entwürfe und dieses Vertrags; kein
Paket ändert gemeinsame Dateien. Nach jeder Welle führt der Koordinator zusammen (Registrierung,
`Program.cs`, `MenuCatalog.cs`, `screens.tsx`, Migrationen, Befehle der Übernahme), baut und testet.

| Welle | Gleichzeitig | Wartet auf | Benutzbarer Stand danach |
|---|---|---|---|
| 0 Vorarbeiten | V-01 Rechenkern · V-02 Datentypen · V-03 Integrationsgerüst · V-04 Maske mit Datensatz öffnen · V-05 Kunden und Adressen nach Ids · dazu die laufenden VA-1 bis VA-4 | nichts | Für Benutzer nichts Neues. Abschnitte 3 und 4 sind gebaut und getestet (T-01 bis T-29). |
| 1 Kerne | Offerte: O1 Kern, O2 Positionen und Summen, O3 Verkehrsträger und Kalkulation, O4 Druck (Stufe 1) · Dossier: D1 Kern, D2 Checkliste, D5 Seite, D6 (Bauteil Checkliste) · Auftrag: A1 Fundament, A2 Rechenkern-Rest (Zeiten, Serie, Nummer, Status) | Welle 0: O2 auf V-01, VA-2, VA-3; O1, D1, A1 auf V-02, VA-1; D5 auf V-04; O3-Oberfläche auf V-07 | **Offerte:** anlegen, Etappen, Adressen, Positionen, Summen mit MwSt., Verkehrsträger mit Kalkulation, PDF-Vorschau ohne Briefkopf. **Dossier:** anlegen ohne Offerte, suchen, Checkliste zuweisen und abhaken. **Auftrag:** noch keine Maske. |
| 2 Ausbau | Offerte: O5 Mail (Nachfassen, sobald V-09 steht), O6 Übernahme, O7 Übergabe (2.2) · Dossier: D3 Aufträge im Dossier (mit Ersatz für P-3), D4 Abschluss und Angebote (2.3), D6 (Auftragsteil, noch ausgeblendet) · Auftrag: A3 Kopf mit den Angeboten aus 2.4, A4 Etappe und Positionen, A5 Oberfläche Kern, A8 Übernahme | Welle 1 der eigenen Maske: A3, A4, A5, A8 auf A1 (A4 auch auf V-01, VA-2); O7 auf O1 bis O3; O5 auf O4 und V-08; D3 und D4 auf D1, D2 | **Offerte:** dazu Mail. **Dossier:** dazu Abschlussdatum (nur Dossiers ohne Aufträge). **Auftrag:** eigene Maske: anlegen mit Kunde und Bereich (noch ohne Dossier), Etappen, Positionen, Adressen, Bedarf, Summen. Jede Maske arbeitet noch für sich. |
| 3 Verbund | V3-A: Adapter P-1, P-2, Oberfläche Auftrag («Neu» über das Dossier, Sprünge) · V3-D: Adapter P-3 bis P-7, Oberfläche Dossier («Offerte wählen», Auftragsleiste) · V3-O: Adapter P-8, Oberfläche Offerte («Dossier anlegen», Verweise) · danach V3-R: Registrierung, T-30, durchgehende Tests des Ablaufs 1.5 · gleichzeitig: A6 Ressourcen und Disposition, A7 Zusatzreiter und Papiere, D7 Übernahme, O4 Druck (Stufe 2) | Welle 2: V3-A auf O7 und D4; V3-D auf O7 und A3; V3-O auf D4; V3-R auf die drei anderen; A7-Papiere auf A4 und A6; D7 auf D3 | **Durchgehend:** Offerte → Dossier mit Offerte → Auftrag als Abschrift der Offerte; die Offerte wechselt auf «Auftrag erfasst»; Aufträge im Dossier kopieren, verschieben, löschen; ein abgeschlossenes Dossier sperrt seine Aufträge. Im Auftrag dazu Ressourcen, «Disponieren», Serie, International, Schadenfall, Papiere. |
| 4 Abschluss | Läufe der Übernahme in dieser Folge: `offers`, `offer-positions`, `offer-calculations` → `dossiers`, `dossier-steps` → `orders` bis `order-number-counters` (AE 7) → `dossier-links` → `order-links` · V-09 mit Nachfassen und täglichem Abgleich · V-12 Dokumentablage mit den Reitern «Dokumente» · V-14 · Schritt-Aktionen 1000 bis 1002 (nach Reg. C-045) · Kopieren in einen anderen Bereich (nach Reg. C-048) | Welle 3; die genannten Antworten des Auftraggebers | Altdaten in allen drei Masken; Dokumente; Nachfass-Mail; alles Übrige. |

Die Verbund-Pakete der Welle 3:

| Paket | Eigene Ordner | Inhalt |
|---|---|---|
| V3-A | `H/src/Helios.Api/Integration/Order/Orders/` (nur `QuotationHandoverSourceAdapter.cs`, `QuotationHandoverMapping.cs`, `DossierDirectoryAdapter.cs`), `H/tests/Helios.Api.Tests/Integration/Order/`, `H/web/src/features/order/orders/NewOrderDialog.tsx` | P-1, P-2; Zuordnung 2.7; «Neu» nach 2.8 |
| V3-D | `H/src/Helios.Api/Integration/Project/Business/`, `H/tests/Helios.Api.Tests/Integration/Project/`, Dialog «Offerte wählen» und Auftragsleiste in `H/web/src/features/project/dossiers/` nach den Dateien aus DE 8.4 | P-3 bis P-7; Hinweis nach 2.9 |
| V3-O | `H/src/Helios.Api/Integration/Quotation/OfferHandover/`, `H/tests/Helios.Api.Tests/Integration/Quotation/`, Eintrag in `offerToolbarActions` (OE 8.1) | P-8; «Dossier anlegen», Verweise nach 2.8 |
| V3-R | `H/src/Helios.Api/Integration/IntegrationRegistration.cs`, `H/tests/Helios.Api.Tests/Integration/Business/` | Registrierung aller Adapter; T-30; Ablauf 1.5 samt Fehlerfällen |

---

## 7. Aufgelöste Widersprüche

| Nr. | Punkt | Was die Entwürfe sagten | Was gilt |
|---|---|---|---|
| W-01 | Ort der Ports | OE 6.1: im Ordner des Pakets · DE 6.1: `…Application/<Ordner>/Ports/` · AE 6.1: `Common/Ports/` | `…Application/Common/Ports/`, eine Datei je Port (M-2; Entscheid 1) |
| W-02 | Ersatz-Umsetzung, Registrierung | OE: nicht geregelt · DE 6.1: «nicht verfügbar», `IsAvailable` nur an einigen Ports · AE 6.1: `Unavailable…` ohne `IsAvailable`, dazu Schalter `Helios:Order:RequireDossier` | `Unavailable<Port>` mit `IsAvailable` an jedem Port, Adapter über `AddHeliosIntegration`, Fähigkeiten je Maske; der Schalter entfällt (M-5 bis M-7, 2.4) |
| W-03 | Abschlussart des Dossiers | AE 6.1, R-33: `ClosingTypeNumber`, Sperre bei Abschlusstyp 3 · DE 3.5: keine Abschlussart | Zustand `IsActive`, `IsOpen`, `ClosingDate` (2.9; Entscheid 2) |
| W-04 | Verschieben eines Auftrags | AE 8.3: `MoveOrderToDossier` ohne Rückgabe · DE 6.9 G-4 | liefert die mitverschobenen Unteraufträge, alle Ebenen (2.4; Entscheid 3) |
| W-05 | Namen und Beträge in Kurzangaben | DE 6.4: Kundenname in `DossierOrderSummary` · AE 6.3: `OrderSummaryDto` ohne Kunde, mit Summe · OE 5.10: `OfferOptionDto` mit `DisplayName` und `TotalExclVat` | Ids und eigene Felder, keine Beträge; Namen gebündelt über eigene Ports (2.1; Entscheid 4) |
| W-06 | Status 10 der Offerte | OE 3.6: setzt das Dossier · DE R-05a: das Dossier setzt nie einen Status | niemand setzt 10; 15 als Folge nur über `MarkOfferOrdered` (2.9; Entscheid 5) |
| W-07 | Offerte in mehreren Dossiers | OE 5.10: überlässt es dem Dossier · DE A-Dos-18: erlaubt als Annahme | wie im Original zulässig, mit Fundstellen; höchstens eine Offerte je Dossier (2.9; Entscheid 6) |
| W-08 | Ort des Rechenkerns | OE 8.2: `OfferCalculator` im Modul · AE 2.4, 8.3: eigener Kern im Modul, «lässt sich verschieben» | einmal in `Helios.Shared.Domain.Pricing` (4; Entscheid 7) |
| W-09 | Summen aus gerundeten oder ungerundeten Zeilen | OE 4.2, 4.3: Zeile gerundet, Summe der gerundeten Werte · AE R-04, R-06, R-10: Summe aus ungerundeten Zeilenwerten, gespeichert wird gerundet | gerundete Zeilen, `T = N − ΣD`, Summe der gerundeten Werte (RK-3, RK-5, RK-8). Grund: Das Original speichert die Zeilenwerte mit zwei Stellen, und Druck und Nachfassen summieren die gespeicherten Werte; nur die Anzeige im Client rechnet ungerundet. `T = N − ΣD` gilt neu auch für die gespeicherten Werte (im Original einzeln gerundet). |
| W-10 | Rabattstufen 2–4 | OE F-01: gibt es nicht · AE R-04: gerechnet, ohne Oberfläche | Der Kern rechnet sie (RK-5). Die Offerte übergibt 0, bis ihre Übernahme zeigt, ob Altdaten sie tragen (OE 7); der Auftrag führt sie weiter. Für neue Belege sind sie in beiden Masken 0. |
| W-11 | MwSt. | OE 4.3: Teil der Summen, gespeichert, Code als Abschrift · AE 4.6: nur beim Druck, Code aus dem Artikel | eine Funktion (RK-12). Die Offerte speichert, der Auftrag rechnet beim Druck; beide mit dem `VatCodeId` der Position. |
| W-12 | Momentaufnahmen bei der Umwandlung | AE 5.2: aus `IItemCatalog` neu gelesen · OE 3.4: Abschrift an der Position | aus der Offerte übernommen (2.7); sonst rechnete der Auftrag dieselben Zeilen mit anderen Kennzeichen |
| W-13 | Kennzeichen «hat Fremdwährung» | OE 8.2: `HasForeignCurrency` · AE 8.3: nur der Kurs | Kurs 1 ohne Fremdwährung; die Felder tragen dieselben Werte (RK-11) |
| W-14 | Kurs am Stichtag | OE 4.5: `GetCurrency(Id, RateDate)` (verlangt das Recht der Maske «Währung») · AE Paket 4: neue Datei im Modul Finanzen | `GetExchangeRate` (VA-2); AE Paket 4 ändert das Modul Finanzen nicht |
| W-15 | Benutzer-Auswahl, Standardpreisliste | OE 6.2: `ListUsers` · DE 8.1: eigenes Paket 0 · OE 6.3, AE 6.2: fehlt; `PriceListLegacyId` | VA-1 und VA-3, zentral (5) |
| W-16 | Namen der drei Zuständigen | OE: `ClerkUserId`, `ConsultantUserId`, `SalesUserId` · DE: `ResponsibleUserId`, … · AE: `ResponsibleUserId`, `ExternalUserId`, `AccountManagerUserId` | zwischen Modulen `BusinessResponsibles` (K-5) |

| W-17 | Zwei Textfelder des Verkehrsträgers | OE 3.5: `ChargeableWeightText`, `MotorVehicleText` · AE 3.6: `PortOfDeparture`, `PortOfArrival` · DE 6.4: Suche nach Abgangs- und Ankunftshafen | Namen der Offerte in beiden Modulen; die beiden Suchkriterien entfallen (2.9) |
| W-18 | Anlegen eines Auftrags | DE 6.4: `NewOrderForDossier` mit allen Vorgaben · AE 5.1: der Auftrag holt die Vorgaben selbst · DE 6.9 G-2: «Neu» in der Maske Auftrag ruft `EnsureDossierOrderLink` | `CreateOrder(DossierId, QuotationId?, …)` holt die Vorgaben über P-2. Es gibt einen Weg: `AddOrderToDossier`, auch aus der Maske Auftrag (2.3, 2.8). |
| W-19 | Versionsmarke beim Löschen | AE 8.3: `DeleteOrder(Id, ExpectedVersion)` · DE 8.3: `RemoveOrderFromDossier` ohne Version (G-5) | Die Kurzangabe trägt `Version`; `RemoveOrderFromDossier(…, ExpectedOrderVersion)` (2.3) |
| W-20 | Vorschlag aus der Offerte | DE R-05, 6.9 G-6: Sparte, Rechnungsadresse, Benutzer und Etappendatum fehlen in der Auswahlzeile; kein Filter nach Sparte · OE 5.10 | `GetOfferDossierProposal`; `SearchOfferOptions` mit `BranchId` (2.2) |
| W-21 | Suche und Abschluss des Dossiers | DE 6.4 erwartet Angaben des Auftrags · AE 6.3 bietet sie nicht | `FindDossierIdsByOrderCriteria`, `GetDossierOrderFacts` (2.4) |
| W-22 | Kunde in die Offerte schreiben | DE R-05a, `IDossierQuotationWriter` · OE bietet nichts | `AssignOfferCustomer` (2.2) |
| W-23 | Auftrag gelöscht: Folge für die Offerte | in keinem Entwurf geregelt; OE 3.6, 5.6 hängen Schreibschutz und Löschverbot an `OrderedAt` und `OfferOrderLink` | `ReleaseOfferOrder` als Nachmeldung von `DeleteOrder` (2.2, 2.4) |
| W-24 | Offerte löschen, die ein Dossier führt | nicht geregelt | verweigert (2.2, P-8) |
| W-25 | Dokumente bei der Umwandlung | Original hängt um · AE N-09: zusätzlich zeigen · OE: nicht entschieden | nichts wird umgehängt (2.7) |
| W-26 | Wer die Beziehung Auftrag–Dossier führt | beide (`OrderEntry.DossierId`, `DossierOrder`), ohne Rangfolge; DE 6.4: `GetSummariesAsync(dossierId, orderIds)` | Wahrheit beim Auftrag; das Dossier liest mit `ListAsync(dossierId)` (1.4, P-3) |
| W-27 | Typ der Auftragsnummer | DE 6.4: `long` · AE 3.2: `int` | `int` |
| W-28 | Frachteinheiten | OE 4.8: alles ganzzahlig, nur in der Oberfläche · AE 4.10: m³ auf eine Stelle, Funktion im Modul | eine Funktion in der Oberfläche, m³ auf eine Stelle (V-07) |
| W-29 | Sprache der Texte | OE 3.2: `Language` an der Offerte · AE 3.2: kein Feld | der Auftrag führt `Language` aus der Offerte (2.7) |
| W-30 | Abgleich Offerte–Auftrag | OE 5.10: gehört zum Auftrag · AE 5.2: `ReconcileQuotationLinks` | beim Auftrag; täglich über V-09; meldet auch Löschungen (2.4) |
| W-31 | Rechte über Modulgrenzen | nicht geregelt | M-9 |
| W-32 | Zähler der Auftragsnummer | Reg. C-019: `ORDER_NO_<Kürzel>` · AE 3.10: Bereichsnummer | Bereichsnummer, belegt (V-06). Die Zeile C-019 des Registers ist an dieser Stelle ungenau; sie wurde hier nicht geändert. |

Die Punkte G-1 bis G-8 aus DE 6.9 sind damit entschieden: G-1 → W-03, G-2 → W-18, G-3 → W-05,
G-4 → W-04, G-5 → W-19, G-6 → W-20, G-7 → W-06, G-8 → 2.9.

---

## 8. Annahmen und offene Punkte

**Annahmen dieses Vertrags** (bei der Abnahme zu bestätigen):

| Nr. | Annahme | Stelle |
|---|---|---|
| N-1 | Wer im Dossier Aufträge anlegt, kopiert, verschiebt oder löscht, braucht auch das Recht der Maske Auftrag. | M-9 |
| N-2 | Wird der letzte Auftrag einer Offerte gelöscht, ist die Offerte wieder bearbeitbar; ihr Status bleibt 15, bis der Benutzer ihn ändert. | 2.2 |
| N-3 | Eine Offerte, die ein Dossier führt, lässt sich nicht löschen. | 2.2 |
| N-4 | Verschieben nimmt Unteraufträge aller Ebenen mit (Original: eine Ebene). | 2.4 |
| N-5 | Ein inaktives Dossier sperrt seine Aufträge wie ein abgeschlossenes (Original: die Auftragsmaske prüft nur den Abschluss). | 2.9 |
| N-6 | Der Auftrag druckt in der Sprache der Offerte, aus der er entstand. | 2.7 |
| N-7 | MwSt. im Pauschal-Modus wird im Verhältnis der Zeilentotale verteilt (aus OE 4.4). | RK-12 |
| N-8 | m³ aus cu.ft. wird auf eine Stelle gerundet (Original: ganze Zahl). | V-07 |

**Nur der Auftraggeber kann entscheiden** (Register, Abschnitt C; bis zur Antwort gilt das dort
genannte «Vorläufig»): C-038 optionale Etappen in der Summe · C-039 Gesamtrabatt auf Gebühren ·
C-040 Offerte in mehreren Dossiers · C-041 feste Vorgaben für Berater, Verkäufer und
Zahlungskondition · C-042 Absender der Mails · C-043 Nachfass-Mail · C-044 Umfang der Übernahme der
Offerten · C-045 Dokumente der Checklisten · C-046 Altdaten der Dossiers · C-047 Listen im
Lagerprogramm · C-048 Referenzaufträge · C-049 Recht «Disponieren».

**Offen ohne Frage an den Auftraggeber:**

- Ob Altdaten die Rabattstufen 2–4 tragen, zeigen die Übernahmen (OE 7, AE 7). Tragen Offerten sie,
  erhält `Offer` die drei Felder; der Rechenkern ändert sich nicht.
- Die Zuordnung «Vorlage des Checklistenpunkts → Papier des Auftrags» für die Schritt-Aktionen 1000
  bis 1002 folgt der Antwort auf C-045.
- Wann die Anzeigekopie des Kundennamens im Dossier aufgefrischt wird (`Dossier.RefreshCustomerCopy`,
  DE 8.2), nennt DE nicht; es betrifft nur das Dossier.
- Die Masken Offerte und Auftrag sind in der Oberfläche fast gleich aufgebaut (Positionen,
  Etappenadressen, International). Gemeinsame Bauteile dafür regelt dieser Vertrag nicht.
