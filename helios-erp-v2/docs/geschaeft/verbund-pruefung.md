# Prüfung des Verbunds gegen die Datenbank (Paket V3-R)

Stand: 25.11.2026. Ergänzt die Tests in `tests/Helios.Api.Tests/Integration/Business/` um das, was
mit Attrappen nicht sinnvoll prüfbar ist: Abbildung in EF Core und PostgreSQL (Spalten, `xmin`,
Abfragefilter, Zähler der Auftragsnummer), die Folge der Speicherklammern über die echten
Kontexte und die Antworten der HTTP-API. Ablauf und Regeln: Geschäftskern-Vertrag 1.5, 1.2, 2.7, 2.9.

## Was die Tests schon abdecken (ohne Datenbank)

| Gegenstand | Test |
|---|---|
| Registrierung P-1 bis P-8 und Stammdaten-Ports, alle 176 Handler der drei Module auflösbar | `BusinessRegistrationTests` |
| T-30: Offerte und Auftrag rechnen dieselben Positionen gleich (6 Köpfe, alle Arten, MwSt.), Abschrift 2.7 erhält Beträge und Reihenfolge | `OfferOrderPricingParityTests` |
| Ablauf 1.5 mit Folge der Aufrufe und Speicherklammern, zweiter Auftrag, S-1, gesperrtes Dossier (Dossier und Auftrag), gelöschte Offerte, kein Recht, S-2 mit Abgleich, S-6 mit «Checkliste nachtragen» | `AddOrderToDossierFlowTests` |
| `HeliosDbContext` verwirft seine Änderungen bei einem Versionskonflikt | `HeliosDbContextConflictTests` |

## Vorbereitung

- Host mit Datenbank der Entwicklung, alle Migrationen eingespielt. Jede ändernde Anfrage trägt die
  Kopfzeile `X-Helios-Request: 1`; angemeldet wird mit `POST /api/v1/auth/login`
  (`{ "userName", "password", "companyId" }`), danach gilt das Sitzungs-Cookie.
- Benutzer A mit `project.dossiers.view/edit/delete`, `order.orders.view/edit`,
  `quotation.offers.view/edit`; Benutzer B wie A, aber ohne `order.orders.edit`; für den Abgleich
  (P-3) ein Administrator (`system.administrator`).
- Eine Offerte O im Status 1, nicht umgewandelt, mit Kunde, Rechnungsadresse, Fremdwährung (z. B. EUR),
  Gesamtrabatt, einer festen und einer optionalen Etappe, Positionen aller Arten (auch Lagermiete,
  Gebühr, «Pauschalpreis», nicht rabattberechtigt) und einem Verkehrsträger mit Kalkulationszeile.
- Festhalten (Ausgangswerte): `GET /api/v1/quotation/offers/{O}` (`statusNumber`, `orderedAt`,
  `isLocked`, `exchangeRate`), `GET /api/v1/quotation/offers/{O}/amounts`,
  `GET /api/v1/quotation/offers/{O}/snapshot`; per SQL (nur lesen) die Anzahl Zeilen in
  `orders.order_entries` und den Stand von `orders.order_number_counters`.

## P-1: Durchgehender Ablauf «Auftrag hinzufügen»

| Nr. | Schritt | Erwartet |
|---|---|---|
| 1 | `POST /api/v1/project/dossiers` mit `quotationId = O` und einem Kunden K (≠ Kunde der Offerte) | 201, Dossier D mit `quotationId = O` |
| 2 | `GET /api/v1/project/checklists/options` (ohne «Projekt», Sparte von D) | Checkliste C |
| 3 | `POST /api/v1/project/dossiers/{D}/orders` mit `{ "checklistId": C }` | 201, `{ "orderId": A1 }` |
| 4 | `GET /api/v1/project/dossiers/{D}/orders` | eine Zeile: `orderId = A1`, `checklistId = C`, `dossierOrderId` gesetzt, `orderVersion` > 0 |
| 5 | `GET /api/v1/project/dossiers/{D}/steps?dossierOrderId=…` | je Punkt von C ein Schritt |
| 6 | `GET /api/v1/order/orders/{A1}` | `dossierId = D`, `quotationId = O`, Debitor K, Rechnungsadresse und Zuständige der Offerte, `language` der Offerte, `orderDate` = heute, `exchangeRate` = Kurs der Offerte (nicht der heutige), Rabatt der Offerte, Stufen 2–4 = 0, Nummer im Kreis des Bereichs |
| 7 | `GET /api/v1/order/orders/{A1}/tasks`, Positionen je Etappe | Etappen in der Folge der Offerte, Option als Option, leeres «Datum von» = Auftragsdatum; Positionen in der Reihenfolge der Anzeige der Offerte, Beträge (Haus- und Fremdwährung) unverändert wie im Snapshot, Lagermiete als Miete mit Kennzeichen |
| 8 | `GET /api/v1/order/orders/{A1}/totals` gegen `GET /api/v1/quotation/offers/{O}/amounts` | `netAmount = subtotal`, `discountAmount = discount`, `totalAmount = totalExclVat` (Fremdwährung ebenso); `vatAmount` und `totalInclVat` gleich, ausser ein MwSt.-Satz hat zwischen Offert- und Auftragsdatum gewechselt (Stichtag, Reg. C-037) |
| 9 | `GET /api/v1/order/orders/{A1}/carriers` | Verkehrsträger mit `pieceCount = collisCount`, Verkaufsbetrag, Kalkulationszeile |
| 10 | `GET /api/v1/quotation/offers/{O}` | `statusNumber = 15`, `orderedAt` gesetzt, `isLocked = true` |
| 11 | `GET /api/v1/order/orders/by-quotation/{O}` | enthält A1 |
| 12 | SQL (lesen): `quotation.offer_order_links`, `project.dossier_orders`, `project.dossier_steps`, `orders.order_number_counters` | je eine neue Zeile für A1; Zähler um 1 höher |
| 13 | Schritt 3 wiederholen | zweiter Auftrag A2, ebenfalls Abschrift; zweite Zeile in `offer_order_links`; `orderedAt` unverändert; Journal der Offerte «Weiterer Auftrag erfasst» |

## P-2: Fehlerfälle

Nach jedem Fall gilt: keine neue Zeile in `orders.order_entries`, `project.dossier_orders`,
`quotation.offer_order_links`; `orders.order_number_counters` unverändert; die Offerte unverändert.

| Nr. | Vorgehen | Erwartet |
|---|---|---|
| F-1 (S-1) | Schritt 3 mit einer Checkliste mit «Projekt» bzw. einer anderen Sparte | 422, `code` mit Regel `project.dossier_order.checklist_not_for_order` bzw. `…checklist_branch_mismatch` |
| F-2 (S-1) | Kunde K sperren, Schritt 3 | 422, `project.dossier_order.customer_blocked`; Sperre danach aufheben |
| F-3 (gesperrt) | `PUT /api/v1/project/dossiers/{D}/active` mit `{ "version", "isActive": false }`, Schritt 3 | 422, `project.dossier_order.dossier_locked`; danach wieder aktivieren |
| F-4 (gesperrt, Auftrag) | D inaktiv, dann `POST /api/v1/order/orders` mit `{ "dossierId": D, "quotationId": O }` | 422, `order.order.dossier_locked`; die Offerte wird nicht gelesen |
| F-5 (Abschluss) | Neues Dossier D2 mit O, ohne Aufträge: `PUT /api/v1/project/dossiers/{D2}/closing` mit Abschlussdatum gestern, Schritt 3 für D2 | 422, `project.dossier_order.dossier_locked` (lehnt R-26 das Datum ab, entfällt der Fall) |
| F-6 (Recht) | Als Benutzer B Schritt 3 | 403; als A ohne `quotation.offers.view`: ebenfalls 403 |
| F-7 (gelöschte Offerte) | Über die API nicht erreichbar: Eine Offerte, die ein Dossier führt, lässt sich nicht löschen (Vertrag 2.2 c). Nur in einer Wegwerf-Datenbank: Offerte per SQL als gelöscht markieren, Schritt 3 | 404; nichts entstanden |

## P-3: Nachmeldung und Abgleich (S-2, S-5)

Ein Versionskonflikt an der Offerte während `MarkOfferOrdered` lässt sich über die API nicht
zuverlässig auslösen (das Fenster zwischen Lesen und Speichern liegt im selben Befehl). Abgedeckt durch
`HeliosDbContextConflictTests` (echter Kontext, Konflikt über ein Abfangglied) und
`AddOrderToDossierFlowTests.S2_…`. Gegen die Datenbank bleibt der Abgleich:

| Nr. | Vorgehen | Erwartet |
|---|---|---|
| A-1 | Nur in einer Wegwerf-Datenbank: die Zeile von A1 in `quotation.offer_order_links` als gelöscht markieren (Zustand nach gescheiterter Nachmeldung); als Administrator `POST /api/v1/order/orders/reconcile-quotation-links` | 200, `marked` ≥ 1, `failed = 0`; die Verknüpfung ist wieder da, Status 15 |
| A-2 | A-1 sofort wiederholen | 200, `failed = 0`; keine neue Zeile, kein neuer Journaleintrag (S-3) |

## P-4: Auftrag ohne Verknüpfung (S-6) und «Checkliste nachtragen»

| Nr. | Vorgehen | Erwartet |
|---|---|---|
| V-1 | `POST /api/v1/order/orders` mit `{ "dossierId": D, "quotationId": O }` (der Weg ohne Dossier-Befehl; erzeugt den Zustand von S-6) | 201, Auftrag A3 mit `dossierId = D` |
| V-2 | `GET /api/v1/project/dossiers/{D}/orders` | A3 erscheint mit `dossierOrderId = null`, `checklistId = null` («ohne Checkliste») |
| V-3 | `PUT /api/v1/project/dossiers/{D}/orders/{A3}/checklist` mit `{ "checklistId": C }` | 200, `{ "dossierOrderId" }`; Schritte von C angelegt |
| V-4 | V-3 wiederholen | 200, dieselbe `dossierOrderId`, keine doppelten Schritte |

## Aufräumen

Aufträge A1 bis A3 über `DELETE /api/v1/project/dossiers/{D}/orders/{id}?orderVersion=…` löschen
(nach dem letzten: `orderedAt` der Offerte leer, Status bleibt 15, Vertrag 2.2), dann die Dossiers.
