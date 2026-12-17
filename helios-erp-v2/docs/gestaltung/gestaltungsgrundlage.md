# Gestaltungsgrundlage – verbindliche Festlegung

Stand: 25.11.2026, nachgeführt nach der Umstellung der Masken (Bausteine aus der Lückenliste, Abschnitt 5.8).
Auftrag des Auftraggebers: «Die ganze App soll viel moderner und professioneller
aussehen als jetzt – aber alles soll am gleichen Ort auffindbar sein (die Leute wollen nichts Neues
lernen, aber es soll einfach viel moderner aussehen).»

Dieses Dokument ist die Anleitung für alle, die eine der 37 bestehenden Masken umstellen oder eine
neue Maske bauen. Es legt fest:

1. die Werte, über die das Aussehen an **einer** Stelle eingestellt wird (`web/src/index.css`),
2. die Bausteine, aus denen jede Maske besteht (`web/src/components/ui`, Einstieg `index.ts`),
3. wie eine bestehende Maske mechanisch umgestellt wird (Zuordnung «heute → künftig»),
4. was dabei nicht wandern darf und was eine Maske danach nicht mehr enthalten darf.

Der Rahmen (Kopfleiste, Menü, Registerkarten, Startseite, Anmeldung, Dialoge der Anmeldung) ist
bereits umgestellt und dient als Vorbild: `web/src/app/*.tsx`, `web/src/features/auth/*.tsx`.

## 1. Richtung

Ruhig, klar, professionell – eine Geschäftsanwendung, in der den ganzen Tag gearbeitet wird.

- Helle, fast weisse Flächen auf sehr hellem, neutralem Grund.
- Feine 1-px-Linien statt kräftiger Rahmen und grauer Balken. Ordnung entsteht durch Abstand,
  Gewicht und Grösse der Schrift, nicht durch Kästen.
- **Eine** Akzentfarbe (Marke) für Auswahl, Fokus und die Hauptaktion. Rot, Gelb und Grün stehen
  nur für Zustände (Fehler, Warnung, Erfolg).
- Radien 6 px (Bedienelemente) und 10 px (Karten, Menüs, Dialoge). Schatten nur für das, was
  über der Anwendung schwebt (Menüs, Dialoge).
- Dichte, aber luftige Zeilen: Eingabefelder und Schaltflächen 32 px, Tabellenzeilen 32–33 px.
  Zahlen und Beträge mit gleich breiten Ziffern (`tabular-nums`), rechtsbündig.
- Dezente Übergänge (140 ms); wer im Betriebssystem «Bewegung reduzieren» gewählt hat, sieht keine.
- Schrift: Systemschriften (`Segoe UI Variable Text`, `Segoe UI`, …), Grundgrösse 14 px. Nichts
  wird aus dem Netz geladen – keine Schriften, keine Bilder. Sinnbilder sind eigene Inline-SVG.

Schriftgrössen und ihre Aufgabe:

| Klasse | Grösse | Aufgabe |
|---|---|---|
| `text-xl font-semibold` | 20 px | Begrüssung der Startseite |
| `text-lg font-semibold` | 18 px | Titel der Anmeldekarte |
| `text-base font-semibold` | 16 px | Titel der Maske (`ScreenTitle`), Titel eines Dialogs |
| `text-sm font-semibold` | 14 px | Titel eines Formulars oder Bereichs (`PaneTitle`), Kopf einer Karte |
| `text-sm` | 14 px | Text, Eingaben, Tabellen, Schaltflächen (Grundgrösse) |
| `text-xs font-semibold uppercase` | 12 px | Überschrift eines Abschnitts (`Section`) |
| `text-xs` | 12 px | Spaltenköpfe, Hilfe- und Fehlertexte, Status, Marken |

## 2. Die Werte (`web/src/index.css`, Block `@theme`)

Jeder Wert ist nach seiner **Aufgabe** benannt. Tailwind macht aus `--color-canvas` die Klassen
`bg-canvas`, `text-canvas`, `border-canvas`; aus `--radius-control` die Klasse `rounded-control`;
aus `--shadow-overlay` die Klasse `shadow-overlay`. Masken verwenden **nur** diese Namen.

### 2.1 Flächen

| Wert | Klasse | Farbe | Wofür |
|---|---|---|---|
| `--color-canvas` | `bg-canvas` | `#f5f5f6` | Hintergrund der Anwendung: Startseite, Anmeldung, Leiste der Registerkarten |
| `--color-surface` | `bg-surface` | `#ffffff` | Fläche: Masken, Leisten, Karten, Eingabefelder |
| `--color-surface-raised` | `bg-surface-raised` | `#ffffff` | Erhöhte Fläche: Menüs, Dialoge |
| `--color-surface-muted` | `bg-surface-muted` | `#f7f7f8` | Zurückgenommene Fläche: Tabellenkopf, gesperrte und nur lesbare Felder |
| `--color-surface-hover` | `bg-surface-hover` | `#efeff1` | Fläche unter dem Mauszeiger: Zeilen, Menüeinträge, zarte Schaltflächen |
| `--color-scrim` | `bg-scrim` | Schwarzblau 45 % | Abdunklung hinter einem Dialog |

### 2.2 Linien

| Wert | Klasse | Farbe | Wofür |
|---|---|---|---|
| `--color-line` | `border-line` | `#e5e5e8` | Normale Linie: Trennlinie zwischen Bereichen und Zeilen |
| `--color-line-strong` | `border-line-strong` | `#d0d1d6` | Kräftige Linie: Rand von Schaltflächen und gesperrten Feldern, Linie unter dem Tabellenkopf |
| `--color-line-control` | `border-line-control` | `#84868e` | Rand von Eingabefeldern (3.5:1 auf Weiss; WCAG 1.4.11 verlangt 3:1) |

### 2.3 Schrift

| Wert | Klasse | Farbe | Kontrast auf Weiss | Wofür |
|---|---|---|---|---|
| `--color-ink` | `text-ink` | `#1f2126` | 16.4:1 | Text |
| `--color-ink-muted` | `text-ink-muted` | `#4a4d55` | 7.9:1 | Gedämpft: Beschriftungen, Spaltenköpfe, Nebenangaben |
| `--color-ink-subtle` | `text-ink-subtle` | `#63666f` | 5.4:1 | Schwach: Hilfetexte, Platzhalter, leere Listen, inaktive Datensätze (auch auf `surface-hover` und `brand-50` noch über 4.5:1) |
| `--color-ink-disabled` | `text-ink-disabled` | `#93959c` | 2.9:1 | Nur für gesperrte Schaltflächen und Menüeinträge – nie für lesbaren Inhalt |
| `--color-ink-on-color` | `text-ink-on-color` | `#ffffff` | – | Auf Farbe: Schrift auf Markenfarbe, Kopfleiste, kräftigem Rot |

### 2.4 Marke (Akzent)

Skala `brand` 50–900: Bordeauxrot nach dem Erscheinungsbild von Welti-Furrer (Auftraggeber,
26.11.2026; Vorlage ist das System «WeltiInside»). Die Werte sind von der Vorlage abgenommen; liegen
die amtlichen Farbwerte vor, wird **diese eine Skala** in `web/src/index.css` ersetzt – keine Maske
ändert sich dabei.

| Stufe | Farbe | Wofür |
|---|---|---|
| `brand-50` | `#fbf1f3` | Fläche der Auswahl (gewählte Zeile, gewählter Eintrag), Fokus in Menüs |
| `brand-100` | `#f6e0e5` | Markierter Text |
| `brand-200` … `brand-400` | `#edc2cc` `#df98a8` `#cb6680` | Reserve für Linien und Schmuck |
| `brand-500` | `#b33c5c` | Reserve |
| `brand-600` | `#9b1c3c` | Hauptaktion, Akzentlinie, Fokus |
| `brand-700` | `#821631` | Hauptaktion unter dem Mauszeiger; Verweise im Text |
| `brand-800` | `#6a1228` | Hauptaktion gedrückt |
| `brand-900` | `#4f0d1e` | Schrift eines gewählten Eintrags |

Abgeleitet: `--color-focus` (= `brand-600`, Fokusrahmen), `--color-header` (weiss, Kopfleiste)
mit `--color-header-ink` (Schrift der Kopfleiste) und `--shadow-header`. Für das Umgebungs-Kennzeichen der Kopfleiste: `--color-signal` `#ffd100` mit Schrift
`--color-signal-ink` `#3a2c00` (8.6:1).

### 2.5 Zustände

Je Zustand vier Werte: kräftiger Ton, zarte Fläche, Linie, Text.

| Zustand | kräftig | zarte Fläche | Linie | Text | Text auf zarter Fläche |
|---|---|---|---|---|---|
| Fehler, heikel | `danger` `#c42b2b` | `danger-soft` `#fdf2f2` | `danger-line` `#f2c4c4` | `danger-text` `#a11a1a` | 7.2:1 |
| Warnung, ungespeichert | `warning` `#b87400` | `warning-soft` `#fff8e8` | `warning-line` `#efd28b` | `warning-text` `#7a4b00` | 7.0:1 |
| Erfolg | `success` `#1f7a45` | `success-soft` `#eef8f2` | `success-line` `#b7dfc6` | `success-text` `#1a6537` | 6.5:1 |
| Hinweis | `info` `#2a6fc4` | `info-soft` `#eef5fd` | `info-line` `#bdd6f4` | `info-text` `#1a4f8f` | 7.5:1 |

Klassen: `bg-danger-soft border-danger-line text-danger-text`, `bg-danger` usw. In Masken kommen
diese Klassen fast nie direkt vor – sie stecken in `Banner`, `Badge`, `FieldError`, `Tr tone=…`.

### 2.6 Radien, Schatten, Übergänge

| Wert | Klasse | Wofür |
|---|---|---|
| `--radius-control` (6 px) | `rounded-control` | Bedienelement: Schaltfläche, Eingabefeld, Menüeintrag |
| `--radius-card` (10 px) | `rounded-card` | Karte, Menü, Dialog |
| `--shadow-overlay` | `shadow-overlay` | Menüs und Untermenüs |
| `--shadow-dialog` | `shadow-dialog` | Dialoge |
| `--default-transition-duration` (140 ms) | `transition-colors` u. ä. | Dauer aller Übergänge |
| `--table-cell-px`, `--table-cell-py`, `--table-edge-px` (unter `:root`) | – (über `Table`, `Th`, `Td`) | Innenabstand der Tabellenzellen und Abstand der ersten und letzten Zelle zum Rand |

`shadow-xs` (hauchfein, von Tailwind) tragen nur Eingabefelder und gefüllte Schaltflächen – über
die Bausteine, nie von Hand.

### 2.7 Grundregeln in `index.css`

- `body`: `bg-canvas`, `text-ink`, Systemschrift, 14 px.
- Alles, was mit der Tastatur erreichbar ist, zeigt einen Fokusrahmen in der Markenfarbe
  (`:focus-visible`), auch ohne eigene Klasse.
- Rollbalken schlank und ruhig; `prefers-reduced-motion` schaltet Übergänge ab.
- Kein Dunkelmodus in dieser Fassung. Die Namen sind so gewählt, dass er später möglich ist: Ein
  dunkles Schema setzt dieselben Variablen unter `:root[data-theme='dark']` neu. Darum darf nirgends
  eine feste Farbe stehen.

## 3. Der Rahmen

| Teil | Aussehen | Datei |
|---|---|---|
| Kopfleiste | 48 px, weiss (`bg-header`) mit dunkler Schrift (`text-header-ink`) und feinem Schatten; der gewählte Menüeintrag trägt eine zarte Fläche im Markenton mit Schrift im Markenton. Links «Helios ERP», daneben das Hauptmenü, rechts Umgebungs-Kennzeichen, Firma, Bereich, Benutzer mit Initialen-Kreis und Menü | `app/Shell.tsx`, Baustein `AppBar` |
| Hauptmenü | Einträge in der Kopfleiste; Menüs und Untermenüs als schwebende Flächen mit Schatten; Tastatur unverändert (Pfeile, Home/End, Escape, Tab) | `app/MenuBar.tsx` |
| Benutzermenü | «Passwort ändern», «Abmelden» | `app/UserMenu.tsx` |
| Registerkarten der Masken | 36 px, heller Grund; aktive Karte mit Fläche und Akzentlinie oben; ungespeicherte Maske mit Punkt; Schliessen-Schaltfläche | `app/Shell.tsx` |
| Startseite | Begrüssung, interne Mitteilungen, Karte «Verfügbare Masken» | `app/StartPage.tsx` |
| Anmeldung | Kopfleiste, ruhige mittige Karte | `features/auth/AuthFrame.tsx`, `LoginPage.tsx` |
| Dialoge | Karte mit Schatten über abgedunkeltem Grund | Baustein `Dialog` |

Ausserhalb des Produktivsystems (die Sitzung nennt ein Umgebungs-Kennzeichen wie «ENTWICKLUNG»)
trägt die Kopfleiste zusätzlich einen durchgehenden Streifen in der Signalfarbe und das Kennzeichen.

Noch im alten Aussehen und beim Umstellen der Masken mitzunehmen:

- `web/src/App.tsx`, Funktion `Splash` (Ladeseite, Fehler der Sitzungsprüfung): Kopf durch
  `<AppBar><ProductName /></AppBar>` ersetzen, Grund `bg-canvas`, die Fehlermeldung als
  `<Banner tone="error" card>` mit `BannerAction`.
- `features/systemadmin/notices/CurrentNotices.tsx` (Block der Startseite): `Card`, `CardHeader`,
  `ListMessage`, `LinkButton`.
- `features/systemadmin/users/SetPasswordDialog.tsx`: `Dialog`, `DialogActions`, `Field`, `TextInput`,
  `Button`. Danach wird `features/auth/authStyles.ts` nicht mehr gebraucht und entfällt.

## 4. Die Bausteine (`web/src/components/ui`)

Import immer vom Einstiegspunkt, nie aus einer einzelnen Datei:

```tsx
import { Banner, BannerAction, Field, FormGrid, Label, Panel, PaneTitle, Screen, ScreenTitle, ScrollArea, Table, TableHead,
  Td, TextInput, Th, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus, Tr } from '../../../components/ui'
```

Alle Bausteine nehmen `className` entgegen. Darüber gibt die Maske **nur Platz und Anordnung** an
(`w-72`, `max-w-3xl`, `col-span-2`, `mt-3`, `shrink-0`) – nie Farben, Ränder, Radien, Schatten oder
Innenabstände. Die HTML-Elemente bleiben die gewohnten; Eigenschaften wie `id`, `aria-*`, `title`,
`ref`, `onChange(event)` werden unverändert durchgereicht.

`className` darf einem Baustein nichts geben, was er schon selbst setzt: Welche von zwei Klassen
derselben Eigenschaft gewinnt, bestimmt nicht die Reihenfolge im Text. Wo eine Maske eine Vorgabe
ersetzen darf, erkennt der Baustein das und lässt seine eigene weg – und nur dort:

| Baustein | Ersetzbare Vorgabe |
|---|---|
| `TextInput`, `NumberInput`, `Select`, `Textarea`, `SearchInput` | Breite `w-full` durch `w-…` |
| `Textarea` | Mindesthöhe durch `min-h-…` oder `h-…` |
| `SidePane` | Breite 20rem durch `w-…` |
| `FormGrid` | Spalten durch `grid-cols-…`, Ausrichtung durch `items-…`, Abstände durch `gap-x-… gap-y-…` |
| `Label` | einzeilig durch `whitespace-normal` |
| `PaneTitle`, `SectionTitle`, `FieldError`, `FieldHint`, `ResultList` | Abstand durch `mb-…` bzw. `mt-…` |
| `Panel scroll`, `ResultList` | Höchsthöhe (65 % bzw. 12rem) durch `max-h-…` |

### 4.1 Aufbau einer Maske

| Baustein | Zweck | Eigenschaften |
|---|---|---|
| `Screen` | Rahmen der Maske: füllt die Registerkarte, Bereiche untereinander | `as` |
| `Toolbar` | Werkzeugleiste oben (siehe 4.2) | – |
| `Split` | Zweigeteilter Inhalt: links `SidePane`, rechts `MainPane` | `as` |
| `SidePane` | Spalte fester Breite: links (Liste, Baum) oder mit `side="right"` rechts, nach dem `MainPane` (Formular neben einer breiten Liste; Linie dann links). Breite über `className` (`w-72`, `w-80`, `w-[30rem]`), sonst 20rem | `as`, `side` (`left` Vorgabe, `right`), `scroll` (rollt als Ganzes), `padded` |
| `MainPane` | Rechter Bereich, nimmt die übrige Breite | `as`, `scroll`, `padded` |
| `Panel` | Bereich mit Innenabstand und Linie darunter: das Formular **über** einer Liste | `as`; `scroll`: langes Formular rollt für sich und nimmt höchstens 65 % der Höhe ein (andere Grenze `max-h-…`), die Liste darunter bleibt sichtbar |
| `ScrollArea` | Rollender Bereich, der den übrigen Platz füllt: darin die Tabelle | `as` |
| `Bar` | Schmale Zeile in einem Bereich: Suche und Filter (`position="top"`, Vorgabe), Zähler und Blättern (`position="bottom"`). Die Teile stehen nebeneinander und teilen sich die Breite; `className="flex-wrap"` lässt eine Zeile mit vielen Teilen umbrechen | `as`, `position` |
| `PaneTitle` | Titel eines Formulars oder Bereichs (`h2`), z. B. Name des gewählten Datensatzes; mit `level={3}` eine Zwischenüberschrift im selben Aussehen («Details», «Textblöcke» in einer `Bar`) | `level` (2 Vorgabe, 3) |
| `Card`, `CardHeader` | Karte mit Kopf für Blöcke auf dem Grund der Anwendung (Startseite); umrandeter Kasten in einem Formular (Liste, Textblock) | `Card`: `as`, `padded` (Innenabstand für Inhalt ohne Kopf); `CardHeader`: `title`, `id`, `actions`, `level` (2 Vorgabe; 3 in einer Maske unter deren Titel), `addon` (Zusatz neben dem Titel, z. B. `<Badge>{count}</Badge>`), `className` (Platz) |

`as` nennt das HTML-Element (`div`, `section`, `nav`, `form`, `aside`, `header`, `footer`). Die
Maske behält das Element, das sie heute hat – ein `form` bleibt ein `form` mit seinem `onSubmit`.

Liste links, Formular rechts:

```tsx
<Screen>
  <Toolbar>…</Toolbar>
  {error && <Banner tone="error" role="alert">…</Banner>}
  <Split>
    <SidePane className="w-[30rem]">
      <Bar>
        <SearchInput type="text" aria-label="Fahrzeuge suchen" placeholder="Suchen (Nummer, Bezeichnung, Schild)" value={filter} onChange={(event) => setFilter(event.target.value)} />
      </Bar>
      <ScrollArea>
        <Table>…</Table>
      </ScrollArea>
      <Bar position="bottom">
        <span>{count} Adressen</span>
        <Pager className="ml-auto" page={page} totalPages={totalPages} busy={listFetching} onPrevious={…} onNext={…} />
      </Bar>
    </SidePane>
    <MainPane as="form" scroll padded onSubmit={…}>
      <PaneTitle>{title}</PaneTitle>
      …
    </MainPane>
  </Split>
</Screen>
```

Formular oben, Liste darunter:

```tsx
<Screen>
  <Toolbar>…</Toolbar>
  <Panel as="form" onSubmit={…}>
    <PaneTitle>{title}</PaneTitle>
    <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">…</FormGrid>
    <button type="submit" hidden disabled={!canSave} />
  </Panel>
  <ScrollArea>
    <Table>…</Table>
  </ScrollArea>
</Screen>
```

Langes Formular oben (es rollt für sich, die Liste bleibt sichtbar): `<Panel as="form" scroll onSubmit={…}>`.

Breite Liste links, Formular als feste Spalte rechts:

```tsx
<Split>
  <MainPane>
    <Bar>…Suche…</Bar>
    <ScrollArea><Table dense>…</Table></ScrollArea>
  </MainPane>
  <SidePane as="form" side="right" scroll padded className="w-[38rem]" onSubmit={…}>
    <PaneTitle>{title}</PaneTitle>
    …
  </SidePane>
</Split>
```

Karte mit Zähler und Aktionen in einer Maske:

```tsx
<Card as="section" aria-label="Kontaktpersonen" className="mt-4 overflow-hidden">
  <CardHeader level={3} title="Kontaktpersonen" addon={<Badge>{contacts.length}</Badge>} actions={<Button size="sm" onClick={add}>Kontakt hinzufügen</Button>} />
  <Table>…</Table>
</Card>
```

### 4.2 Werkzeugleiste

| Baustein | Zweck | Eigenschaften |
|---|---|---|
| `Toolbar` | Leiste; bricht um, wenn sie zu eng wird | – |
| `ScreenTitle` | Titel der Maske (`h1`), ganz links | – |
| `ToolbarButton` | Schaltfläche der Leiste | `onClick`, `disabled`, `title` wie bisher; `primary` Hauptaktion (gefüllt, höchstens eine je Leiste); `danger` heikel (rot); `icon` Sinnbild |
| `ToolbarSeparator` | Feine senkrechte Linie zwischen Gruppen | – |
| `ToolbarStatus` | Statustext am rechten Rand | `tone="muted"` (Vorgabe) oder `"warning"`; `icon` |

```tsx
<Toolbar>
  <ScreenTitle>Kundengruppe</ScreenTitle>
  <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit}>Neu</ToolbarButton>
  <ToolbarSeparator />
  <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
    {save.isPending ? 'Speichert …' : 'Speichern'}
  </ToolbarButton>
  <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete}>
    {remove.isPending ? 'Löscht …' : 'Löschen'}
  </ToolbarButton>
  <ToolbarSeparator />
  <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || isFetching}>
    {isFetching ? 'Lädt …' : 'Aktualisieren'}
  </ToolbarButton>
  {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
  {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
</Toolbar>
```

Feste Sinnbilder der wiederkehrenden Aktionen – in jeder Maske gleich:

| Aktion | `icon` | Variante |
|---|---|---|
| Neu, Neue …, Hinzufügen | `plus` | – |
| Speichern, … speichern | `save` | `primary` |
| Löschen | `trash` | `danger` |
| Aktualisieren, Erneut laden | `refresh` | – |
| Suchen, Preisabfrage, … abfragen | `search` | – |
| Kopieren | `copy` | – |
| Passwort setzen | `key` | – |
| Drucken | `print` | – |
| Vorschau | `preview` | – |
| Zurücksetzen, Verwerfen | `undo` | – |
| Exportieren / Importieren | `download` / `upload` | – |

Eine Aktion ohne passendes Sinnbild bleibt ohne Sinnbild; es wird keines erfunden und keines
zweckentfremdet.

### 4.3 Meldungen

| Baustein | Zweck | Eigenschaften |
|---|---|---|
| `Banner` | Meldung als Streifen unter der Werkzeugleiste | `tone`: `error`, `warning`, `info`, `success`, `neutral` (sachlicher Hinweis ohne Zustandsfarbe, z. B. «Der Datensatz gehört zu einem anderen Bereich»); `role`: `alert` oder `status` (beim Umstellen gilt die Rolle, die heute dort steht); `action`: Aktion am rechten Rand; `card`: als Karte im Inhalt statt als Streifen |
| `BannerAction` | Aktion einer Meldung, unterstrichen in der Farbe der Meldung | wie `button` |

Der Inhalt bleibt, wie er ist: `<p className="font-medium">`, `<p className="text-xs">`,
`<ul className="mt-1 list-inside list-disc text-xs">`. Eine `BannerAction` **im** Inhalt steht unter
dem Text, eine über `action` am rechten Rand – je nachdem, wo die Schaltfläche heute steht.
Eine `Button` in einer Meldung steht in einem eigenen `<div className="mt-3">`.

```tsx
{/* Fehler, bei einem Konflikt mit Aktion */}
{(error ?? loadError) && (
  <Banner tone="error" role="alert">
    <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
    {error && error.details.length > 1 && (
      <ul className="mt-1 list-inside list-disc text-xs">…</ul>
    )}
    {error?.isConflict && !outdated && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
  </Banner>
)}

{/* Warnung mit Aktion rechts */}
{recordGone && (
  <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
    <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
  </Banner>
)}

{/* Der Datensatz wurde inzwischen geändert */}
{outdated && (
  <Banner tone="warning" role="status">
    <p className="font-medium">Der Datensatz wurde inzwischen geändert.</p>
    <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
    <BannerAction onClick={reload} disabled={busy}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
  </Banner>
)}
```

### 4.4 Formular

| Baustein | Zweck | Eigenschaften |
|---|---|---|
| `FormGrid` | Raster: links Beschriftungen, rechts Felder | `as="fieldset"` + `disabled`, wenn das Raster zugleich die sperrbare Gruppe ist; `as="form"` + `onSubmit` (`noValidate`), wenn es zugleich das Formular ist; andere Spalten und Ausrichtung über `className` (`grid-cols-[9rem_1fr]`, `items-center`) |
| `Fieldset` | Sperrbare Gruppe; ohne `framed` ohne eigenes Aussehen, mit `framed` umrandet und mit Legende auf dem Rand | `disabled`; `legend`; `framed`; Anordnung der Felder über `className` (`flex flex-wrap items-end gap-2`) |
| `Label` | Beschriftung | `htmlFor`; `required` (Stern); `stacked` (über dem Feld); `strong` (halbfett in der Schriftfarbe, über einem grossen Feld oder einer Gruppe); `srOnly` (nur für Vorlesehilfen: Suchfeld mit Platzhalter, Feld in einer Zelle); ohne `htmlFor` blosse Beschriftung (`span`) |
| `Field` | Hülle des Eingabeelements mit Fehler- oder Hilfetext | `error`, `hint`, `wide` (über drei Spalten); mit `label`, `htmlFor`, `required` gibt es Beschriftung und Feld zusammen aus; `layout="stacked"` setzt die Beschriftung darüber |
| `FieldError`, `FieldHint` | Fehlertext, Hilfetext als eigene Zeile | wie `p` (`id`, `role`); `FieldHint tone="warning"` für einen warnenden Hinweis, `tone="error"` für einen Hinweis, der rot wird, ohne eine Eingabe zu beanstanden (Zeichenzähler über der Grenze, «… konnten nicht geladen werden») |
| `TextInput` | Einzeiliges Feld (`input`), auch `type="date"`, `"password"`, `"tel"` | alle Eigenschaften von `input`; `invalid`; `mono` (gleich breite Schrift für Kennungen: IBAN, QR-IBAN, BIC, Pfade) |
| `NumberInput` | Zahl oder Betrag: rechtsbündig, gleich breite Ziffern; bleibt ein Textfeld mit `inputMode="decimal"` | wie `TextInput` |
| `Textarea` | Mehrzeiliges Feld; Höhe über `className` (`min-h-80`) oder `rows` | alle von `textarea`; `invalid` |
| `Select` | Auswahlfeld mit den gewohnten `option`-Elementen | alle von `select`; `invalid` |
| `SearchInput` | Suchfeld mit Lupe; `className` gilt der Hülle (Breite) | wie `TextInput` |
| `Checkbox` | Kontrollkästchen mit Beschriftung | `checked`, `onChange(checked)`, `disabled`, `title`; Beschriftung als Inhalt oder `label`; `indeterminate`; ohne Beschriftung mit `aria-label`; `hint` (Erläuterung als zweite, kleine Zeile; Vorlesehilfen lesen sie als Beschreibung); `align="start"` (Kästchen auf der ersten Zeile einer mehrzeiligen Beschriftung, mit `hint` von selbst); `fieldHeight` (so hoch wie ein Eingabefeld: als Feld im `FormGrid` oder in einer Tabellenzeile mit Eingabefeldern) |
| `Section` | Abschnitt mit kleiner Überschrift und feiner Linie | `title`, `hint`, `level` (3 Vorgabe, 2 ohne `PaneTitle` darüber, 4 darunter), `addon` (Zusatz neben dem Titel) |
| `SectionTitle` | Nur die Überschrift eines Abschnitts: gliedert ein langes `FormGrid` und reicht darin von selbst über alle Spalten; in einer `Bar` als kleiner Titel ohne Linie | `level`, `addon`, `rule` (Linie, Vorgabe `true`), `id` |
| `inputClass` | Klassen eines Eingabeelements für Sonderfälle, in denen kein Baustein passt | – |

Zustände der Eingabeelemente – sie ergeben sich aus den Eigenschaften, die Maske setzt keine Klassen:

| Zustand | Auslöser | Aussehen |
|---|---|---|
| normal | – | weisse Fläche, Rand `line-control` |
| Fokus | Tastatur oder Maus | Rand und Ring in der Markenfarbe |
| gesperrt | `disabled`, auch über ein gesperrtes `fieldset` | Fläche `surface-muted`, Rand `line-strong`, Schrift `ink-muted` |
| nur lesen | `readOnly` | wie gesperrt, aber fokussierbar |
| fehlerhaft | `invalid` oder `aria-invalid="true"` | roter Rand, roter Ring im Fokus |

Gesperrte Formulare werden **nicht** mehr durchscheinend gemacht (`disabled:opacity-60` entfällt):
Wer nur Leserecht hat, muss die Werte gut lesen können.

```tsx
<FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
  <Label htmlFor="custgrp-name" required>Name</Label>
  <Field error={fieldError('Name')}>
    <TextInput id="custgrp-name" maxLength={customerGroupLimits.name} aria-required="true"
      aria-invalid={fieldError('Name') !== undefined} value={draft.name} onChange={(event) => set('name', event.target.value)} />
  </Field>

  <Label htmlFor="custgrp-grade">Priorität</Label>
  <Field error={fieldError('Grade')}>
    <TextInput id="custgrp-grade" className="max-w-24" maxLength={customerGroupLimits.grade} value={draft.grade} onChange={(event) => set('grade', event.target.value)} />
  </Field>

  <Label htmlFor="custgrp-department">Bereich</Label>
  <Field error={fieldError('DepartmentId')}>
    <Select id="custgrp-department" className="max-w-md" value={draft.departmentId} onChange={(event) => set('departmentId', event.target.value)}>
      <option value="">(kein Bereich)</option>
      …
    </Select>
  </Field>
</FormGrid>
```

Pflicht-Kennzeichen: `required` an der `Label`, wo das Feld heute `aria-required="true"` trägt oder
die Beschriftung mit « *» endet (dann den Stern aus dem Text nehmen). Der Wortlaut bleibt sonst gleich.

```tsx
{/* Langes Raster, gegliedert: die Überschrift reicht über alle Spalten, der Zusatz steht daneben. */}
<FormGrid className="max-w-6xl lg:grid-cols-[auto_1fr_auto_1fr]">
  …
  <SectionTitle className="mt-3" addon={personLocked && <>– aus Abacus, hier gesperrt</>}>Person</SectionTitle>
  …
  <span />
  <Checkbox fieldHeight checked={draft.isActive} onChange={(checked) => set('isActive', checked)}>Aktiv</Checkbox>
</FormGrid>

{/* Kästchen mit Erläuterung */}
<Checkbox hint="Nicht gewählt: Es wird eine Creditor Reference (SCOR) erstellt." checked={draft.useQrReference} onChange={(checked) => set('useQrReference', checked)}>
  QR-Referenz (wie ESR)
</Checkbox>

{/* Umrandete Gruppe mit Legende */}
<Fieldset framed legend="Absenz erfassen" disabled={busy} className="flex flex-wrap items-end gap-2">
  <Field label="von" htmlFor="empleave-new-from" layout="stacked"><TextInput id="empleave-new-from" type="date" … /></Field>
  …
</Fieldset>

{/* Suchfeld mit Platzhalter: Beschriftung nur für Vorlesehilfen; Kennung in gleich breiter Schrift */}
<Label htmlFor="text-block-filter" srOnly>Textblöcke durchsuchen</Label>
<TextInput id="bank-qr-iban" mono placeholder="CH00 3000 0000 0000 0000 0" … />
```

### 4.5 Listen und Tabellen

| Baustein | Zweck | Eigenschaften |
|---|---|---|
| `Table` | Tabelle (`table`) | `dense`: engere Zellen für Tabellen mit Eingabefeldern und schmale Listen. Enger wird nur der Abstand zwischen den Zellen; der Abstand zum Rand bleibt 16 px, damit Suchzeile (`Bar`), Liste und `ListMessage` fluchten; `singleLine`: eine Zeile je Eintrag, Überlänge endet mit «…» (siehe unten) |
| `TableHead` | Kopf (`thead`), haftet beim Rollen | `sticky={false}` für Tabellen, die nicht selbst rollen |
| `Th` | Spaltenkopf; Breite über `className` (`w-28`) | `numeric` (rechtsbündig); alle von `th` (`scope`) |
| `Tr` | Zeile mit Trennlinie und Hervorhebung unter dem Mauszeiger | `selected` (Auswahl: zarte Markenfläche, Akzentlinie links); `muted` (inaktiver Datensatz); `tone="changed"` / `"invalid"`; `plain` (ohne Hervorhebung); `group` (Gruppenzeile: zurückgenommene Fläche); `focusable` (mit Tab erreichbar, Enter und Leertaste wirken wie ein Klick – für wählbare Zeilen mit `onClick` ohne `CellButton`); `onClick` |
| `Td` | Zelle | `numeric` (rechtsbündig, gleich breite Ziffern); `flush` (ohne Innenabstand, für `CellButton`); `muted` (gedämpfte Schrift für Nebenangaben); `small` (12 px); `mono` (Kennung in gleich breiter Schrift); `tone="changed"` (dieser Wert ist geändert, kräftiger als die Zeile) / `"invalid"` |
| `RowHeader` | Zeilenkopf (`th scope="row"`): die Zelle, die eine Zeile benennt; Vorlesehilfen nennen sie bei jeder Zelle mit. Sieht aus wie eine `Td` | wie `Td` (ohne `flush`); `group` (Kopf einer Gruppenzeile, `scope="rowgroup"`, klein und halbfett) |
| `CellButton` | Schaltfläche, die eine Zelle füllt und die Zeile wählt (Tastatur) | `selected` (setzt `aria-current`), `onClick` |
| `ListMessage` | Text an Stelle der Zeilen: leere Liste, kein Treffer; fluchtet mit der ersten Spalte | `loading`: Ladezeichen vor «Lädt …»; `dense`: unter einer `Table dense`, so hoch wie deren Zeilen |
| `TreeItem` | Eintrag eines Baums in der linken Spalte | `label`, `hint`, `level`, `selected`, `bold`, `onClick` wie bisher; `trailing`; `leading` (Nummer oder Sortierung vor dem Text, rechtsbündig in einer Spalte von 2.5rem) |
| `Pager` | Blättern: «Zurück», «Seite 2 von 7», «Weiter» | `page`, `totalPages`, `onPrevious`, `onNext`, `busy`; `label` (anderer Text, `null` blendet aus) |

```tsx
<ScrollArea>
  <Table>
    <TableHead>
      <tr>
        <Th className="w-14" numeric>Nr.</Th>
        <Th>Bezeichnung</Th>
        <Th className="w-12">Aktiv</Th>
      </tr>
    </TableHead>
    <tbody>
      {visibleVehicles.map((record) => {
        const isSelected = selected.kind === 'vehicle' && selected.record.id === record.id
        return (
          <Tr key={record.id} selected={isSelected} muted={!record.data.isActive}>
            <Td numeric>{record.data.vehicleNumber}</Td>
            <Td flush>
              <CellButton selected={isSelected} onClick={() => select({ kind: 'vehicle', id: record.id })}>
                {record.data.description || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
              </CellButton>
            </Td>
            <Td>{record.data.isActive ? 'Ja' : 'Nein'}</Td>
          </Tr>
        )
      })}
    </tbody>
  </Table>
  {isLoading && <ListMessage loading>Lädt …</ListMessage>}
  {!isLoading && !loadError && vehicles.length === 0 && <ListMessage>Noch kein Fahrzeug erfasst.</ListMessage>}
</ScrollArea>
```

Wählbare Zeile ohne eigene Schaltfläche, Zeilenkopf und Gruppenzeile:

```tsx
<Tr selected={isSelected} focusable onClick={() => select({ kind: 'rate', id: rate.id })}>
  <Td>{formatDate(rate.validFrom)}</Td>
  <Td numeric>{formatRate(rate.rate)}</Td>
</Tr>

<Tr group>
  <RowHeader group>{group.title || 'Ohne Menü'}</RowHeader>
  …
</Tr>
<Tr tone={changed ? 'changed' : undefined}>
  <RowHeader>{label}</RowHeader>
  <Td className="text-center" tone={value !== stored ? 'changed' : undefined}><Checkbox … /></Td>
</Tr>
```

Eine Zeile mit `onClick` ist entweder `focusable` oder enthält eine `CellButton` – nie beides mit
demselben Handler (er liefe sonst bei einem Klick zweimal).

**Eine Zeile je Eintrag (`Table singleLine`).** Listen – die Trefferliste links und reine
Anzeige-Tabellen ohne Eingabefelder in den Zellen – stehen wie im Original-Raster auf einer Zeile je
Eintrag. `singleLine` legt die Spalten fest (`table-fixed`) und macht Kopf und Zellen einzeilig; was
nicht passt, endet mit «…», und den ganzen Text zeigt der Rahmen beim Darüberfahren
(`app/truncationTitles.ts`, gilt für jede Klasse `truncate`) – die Maske setzt dafür kein `title`. Die
kurzen Spalten erhalten über `Th className` eine feste, knappe Breite (Nr. `w-16`, Abk. `w-20`,
PLZ `w-20`, Datum `w-28`, Aktiv/Ja-Nein `w-16`, Sprache `w-28`); die Spalten ohne Breite teilen sich den
Rest, so bekommen Namen und Bezeichnungen den Platz. Eine feste Breite fasst den Kopf und den längsten
üblichen Inhalt samt Zellabstand (24 px, in der ersten und letzten Spalte 28 px; in `dense` 16 bzw.
24 px) – ein gekürzter Spaltenkopf ist ein Zeichen für eine zu knappe Breite. Die festen Breiten zusammen
müssen in der Spalte deutlich Platz lassen. Zellen mit Kästchen, Schaltflächen oder Feldern werden nicht gekürzt; eine
`CellButton` kürzt ihren Text selbst. Steht in einer Zelle Text mit einer `Badge`, kürzt nur der Text
(`<span className="flex items-center"><span className="truncate">…</span><Badge className="ml-2">…</Badge></span>`),
die Marke bleibt sichtbar. Tabellen mit Eingabefeldern in den Zellen (Preise, Kalkulationszeilen,
Perioden) bleiben ohne `singleLine`.

```tsx
<Table dense singleLine>
  <TableHead>
    <tr>
      <Th className="w-16">Nr.</Th>
      <Th>Name</Th>
      <Th className="w-32">Strasse</Th>
      <Th className="w-32">PLZ / Ort</Th>
    </tr>
  </TableHead>
  …
</Table>
```

### 4.6 Registerkarten und Umschalter innerhalb einer Maske

| Baustein | Zweck | Eigenschaften |
|---|---|---|
| `TabBar` | Leiste der Registerkarten mit feiner Linie | `title`: Titel des Formulars links davor (`h2`) |
| `TabButton` | Registerkarte; die gezeigte trägt `aria-current="page"` und die Akzentlinie | `tab`, `current`, `onSelect` wie bisher; `disabled`, `title` |
| `SegmentedControl` | Umschalter: wählt, welche Fassung des Inhalts darunter gezeigt wird – Sprache der Texte, Textblock, Sicht («je Rolle» / «je Maske»). Einträge nebeneinander auf einer Leiste, der gewählte mit zarter Markenfläche und Linie in der Markenfarbe | `items` (je Eintrag `value`, `label`, `title`, `mark`, `markLabel`, `disabled`, `id`, `controls`); `value`; `onChange(value)`; `aria-label` oder `aria-labelledby`; `size` (`md` 32 px Vorgabe, `sm` 28 px); `disabled` |

Registerkarte oder Umschalter? `TabBar` wechselt zwischen Teilen eines Formulars («Allgemein»,
«Bemerkungen»). `SegmentedControl` bleibt im selben Teil und wechselt nur, was darin gezeigt wird.

Der Umschalter ist für Vorlesehilfen eine Gruppe von Registerkarten (`role="tablist"`, `role="tab"`,
`aria-selected`) und wird so bedient: Tab springt auf den gewählten Eintrag, Pfeil links/rechts wählt den
vorigen/nächsten, Pos1/Ende den ersten/letzten, Enter und Leertaste den Eintrag mit dem Fokus. Ein Klick
meldet auch den schon gewählten Eintrag (wie die bisherige Schaltfläche), die Pfeiltasten nur einen Wechsel.
`mark` setzt einen Punkt nach dem Text: `filled` erfasst (Markenfarbe), `empty` leer (blass), `error`
fehlerhaft (rot); Vorlesehilfen hören dazu «erfasst», «leer» oder «fehlerhaft» bzw. `markLabel`.

Die Einträge sind keine Formularfelder. Darum bleibt der Umschalter auch **in** einem gesperrten
`fieldset` bedienbar: Wer nur lesen darf, wechselt Sprache und Textblock; die Felder bleiben gesperrt.
Er bleibt an seinem Platz im Raster – er muss dafür nicht aus dem `FormGrid as="fieldset"` heraus.
`disabled` sperrt ihn ausdrücklich, z. B. solange kein Datensatz gewählt ist.

```tsx
<TabBar title={title}>
  <TabButton current={tab} tab="general" onSelect={setTab}>Allgemein</TabButton>
  <TabButton current={tab} tab="specs" onSelect={setTab}>Technische Daten</TabButton>
</TabBar>

<Label>Sprache</Label>
<SegmentedControl
  aria-label="Sprache der Texte"
  size="sm"
  value={language}
  onChange={setLanguage}
  items={languages.map((entry) => {
    const filled = draft.name[entry].trim() !== ''
    return { value: entry, label: languageLabels[entry], title: `${languageLabels[entry]}: ${filled ? 'erfasst' : 'nicht erfasst'}`, mark: filled ? 'filled' : 'empty' }
  })}
/>
```

### 4.7 Schaltflächen, Marken, Dialog, Ladezeichen

| Baustein | Zweck | Eigenschaften |
|---|---|---|
| `Button` | Schaltfläche ausserhalb der Werkzeugleiste | `variant`: `primary` (Haupt), `secondary` (normal, Vorgabe), `ghost` (zart), `danger` (heikel), `ghost-danger` (zart und heikel: rote Schrift, rote Fläche unter dem Mauszeiger – «Entfernen» in einer Zeile); `size`: `sm` 28 px, `md` 32 px (Vorgabe), `lg` 36 px; `icon`; ohne Text nur Sinnbild (siehe unten); alle von `button` (`type="button"` ist Vorgabe) |
| `LinkButton` | Nebenaktion, die wie ein Verweis aussieht | `tone="brand"` (Vorgabe) oder `"danger"`; `inline` (Schriftgrösse der Umgebung) |
| `Badge` | Kleine Marke für Zustand oder Zähler | `tone`: `neutral`, `brand`, `success`, `warning`, `danger`, `info` |
| `Dialog` | Modaler Dialog; offen, solange er eingehängt ist | `title` oder `labelledBy`; `onClose`; `dismissible`; `cover`; `size`: `sm`, `md`, `lg` |
| `DialogTitle`, `DialogActions` | Überschrift (nur ohne `title`), Zeile der Schaltflächen rechts unten | – |
| `Spinner` | Ladezeichen | `size`, `label` |
| `Chip` | Entfernbare Marke eines gewählten Eintrags in einer Mehrfachauswahl | Inhalt; `onRemove`; `removeLabel` (Name der Entfernen-Schaltfläche, Pflicht mit `onRemove`); `disabled`; `title` |
| `ResultList`, `ResultItem`, `ResultMessage` | Trefferliste unter einem Suchfeld: Kasten, der ab 12rem rollt; Treffer als Schaltfläche über die ganze Breite; Meldung («Sucht …», «Keine Adresse gefunden.») | `ResultItem`: wie `button`, `detail` (Nebenangaben klein und gedämpft); `ResultMessage`: `tone` (`subtle` Vorgabe, `error`) |

```tsx
<Dialog title="Passwort setzen" dismissible={!busy} onClose={onClose}>
  <form onSubmit={…} noValidate className="flex flex-col gap-3.5">
    <Field label="Neues Passwort" htmlFor="pw-new" layout="stacked" error={fieldErrors.next}>
      <TextInput id="pw-new" type="password" autoComplete="new-password" autoFocus invalid={fieldErrors.next !== undefined} value={…} onChange={…} />
    </Field>
    <DialogActions>
      <Button onClick={onClose} disabled={busy}>Abbrechen</Button>
      <Button type="submit" variant="primary" disabled={busy}>Passwort setzen</Button>
    </DialogActions>
  </form>
</Dialog>
```

In Dialogen steht die Hauptaktion rechts aussen, wie heute.

**Schaltfläche nur mit Sinnbild.** Ein `Button` mit `icon` und ohne Text ist quadratisch (28, 32 oder
36 px). Er braucht `aria-label` (Name für Vorlesehilfen, darf genauer sein: «Punkt «Offerte» entfernen»)
und `title` (Hinweis unter dem Mauszeiger: «Punkt entfernen»). Nur für Aktionen, deren Sinnbild ohne
Text eindeutig ist und die sich in einer Zeile wiederholen (Entfernen, Blättern); sonst mit Text.

```tsx
<Button variant="ghost-danger" size="sm" icon="close" title="Punkt entfernen" aria-label={`Punkt «${stepLabel(step)}» entfernen`} onClick={() => removeStep(step)} />

<div className="flex flex-wrap items-center gap-1.5">
  {selectedIds.map((id) => (
    <Chip key={id} removeLabel={`${label} «${labelOf(id)}» entfernen`} onRemove={() => onChange(selectedIds.filter((entry) => entry !== id))}>
      {labelOf(id)}
    </Chip>
  ))}
  <Select aria-label={`${label} hinzufügen`} className="w-auto max-w-56" …>…</Select>
</div>

{term !== '' && (
  <ResultList>
    {isFetching && <ResultMessage>Sucht …</ResultMessage>}
    {error && <ResultMessage tone="error">{error.message}</ResultMessage>}
    {(data ?? []).map((option) => (
      <ResultItem key={option.id} detail={[option.zip, option.city].join(' ')} onClick={() => pick(option)}>{option.displayName}</ResultItem>
    ))}
  </ResultList>
)}
```

### 4.8 Sinnbilder

`<Icon name="…" />`, 16 px, Farbe der umgebenden Schrift. Ein Sinnbild neben einem Text ist Schmuck
und bleibt Vorlesehilfen verborgen; alleinstehend braucht es `title`.

`plus` `save` `trash` `refresh` `search` `close` `chevronDown` `chevronUp` `chevronLeft`
`chevronRight` `arrowLeft` `arrowRight` `arrowUp` `arrowDown` `warning` `info` `error` `check`
`success` `user` `lock` `key` `print` `preview` `edit` `copy` `filter` `calendar` `signOut`
`building` `download` `upload` `undo` `document` `mail`

Für die Werkzeugleiste des Texteditors (`components/richtext/RichTextEditor.tsx`): `bold` `italic`
`underline` `bulletList` `numberedList` `clearFormat`. Dort stehen sie ohne Text; Name und Hinweis
gibt der `title` der Schaltfläche (auch als `aria-label`).

Für die Scanner-App des WMS (`features/warehouse/wms/scanner/`): `menu` `keyboard` `camera` `image`
`barcode`.

Ein neues Sinnbild kommt in `components/ui/icons.tsx` dazu (Raster 24 × 24, Strich 1.75, runde
Enden, keine Füllung) – nie als eigenes SVG in einer Maske, nie aus dem Netz.

## 5. Eine Maske umstellen: «heute → künftig»

Die Umstellung ändert **nur die Darstellung**. Sie besteht aus: Import ergänzen, örtliche Helfer und
Klassenkonstanten löschen, Hüllen und Klassen nach den folgenden Tabellen ersetzen.

### 5.1 Örtliche Helfer (am Ende der Datei) – löschen und importieren

| Heute in der Maske | Künftig | Hinweis |
|---|---|---|
| `function ToolbarButton(…)` (36-mal) | `ToolbarButton` | Aufrufe bleiben; `icon` nach 4.2 ergänzen, «Löschen» erhält `danger` |
| `function Label(…)` (32-mal) | `Label` | Aufrufe bleiben |
| `function Field(…)` (30-mal) | `Field` | Aufrufe bleiben; `wide`, `hint` gibt es weiterhin |
| `function Field({ id, label, … })` (BanksPage) | `Field label="…" htmlFor="…"` | `id` heisst `htmlFor` |
| `const inputClass = …` (40-mal) | `TextInput`, `NumberInput`, `Select`, `Textarea`, `SearchInput` | siehe 5.4 |
| `const thClass`, `tdClass`, `cellClass` | `Th`, `Td` | siehe 5.5 |
| `function TreeItem(…)` | `TreeItem` | Aufrufe bleiben |
| `function TabButton(…)` | `TabButton` in `TabBar` | Aufrufe bleiben |
| `function Check(…)`, `function Flag(…)` | `Checkbox` | `Flag label="…"` → `Checkbox label="…"`; `Check id=…` behält `id` |
| `function Section(…)`, `function Group(…)` | `Section` | Hat der örtliche Helfer das Raster mitgebracht, steht innen ein `FormGrid` (mit den bisherigen Spalten, z. B. `className="grid-cols-[8.5rem_1fr]"`) |
| `function RowButton(…)`, `function SmallButton(…)` | `Button size="sm"` | – |
| `const buttonClass`, `primaryButtonClass`, `secondaryButtonClass` | `Button`, `Button variant="primary"` | – |
| `const linkClass` | `LinkButton` | – |
| `const readOnlyClass` | `TextInput readOnly` | – |
| `const labelClass` (Beschriftung über dem Feld) | `Label stacked` oder `Field label=… layout="stacked"` | – |
| `function Row({ cells, selected, onClick })` | `Tr selected onClick` mit `Td` je Zelle | Zahlenspalte: `Td numeric` |
| `authStyles` (`alertClass`, `inputClass` …) | `Banner card`, `TextInput`, `Button` | `features/auth/authStyles.ts` entfällt, sobald `SetPasswordDialog` umgestellt ist |
| `<dialog>` von Hand, `ModalDialog` | `Dialog`, `DialogActions` | – |

Helfer, die nur diese eine Maske braucht (z. B. `Legend`, `BulkBox`, `TermPicker`, `LanguageSelect`,
`SignInStatus`), bleiben in der Maske – mit den benannten Werten statt fester Farben und, wo sie
Eingabeelemente enthalten, mit den Bausteinen. Trägt ein solcher Helfer denselben Namen wie ein
Baustein, aber andere Eigenschaften (AddressesPage: `TextInput` mit `onChange(value)`), wird er
umbenannt oder seine Aufrufe werden auf den Baustein umgeschrieben. Braucht eine zweite Maske
denselben Helfer, wird er ein Baustein in `components/ui` – keine Kopie.

### 5.2 Rahmen, Werkzeugleiste, Bereiche

| Heute | Künftig |
|---|---|
| `<div className="flex h-full flex-col">` (Wurzel der Maske) | `<Screen>` |
| `<div className="flex items-center gap-2 border-b border-slate-300 bg-white px-4 py-2">` | `<Toolbar>` |
| `<h1 className="mr-4 text-lg font-semibold text-brand-900">` | `<ScreenTitle>` |
| `<span className="mx-1 h-5 w-px bg-slate-300" />` | `<ToolbarSeparator />` |
| `<span className="ml-auto text-xs text-slate-500">Nur Lesen</span>` | `<ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>` |
| `<span className="ml-auto text-xs text-amber-700">…</span>` | `<ToolbarStatus tone="warning">…</ToolbarStatus>` |
| `<span className="ml-auto text-xs text-slate-500">` mit Zähler | `<ToolbarStatus>` |
| `<div className="flex min-h-0 flex-1">` | `<Split>` |
| `<div className="flex w-[30rem] shrink-0 flex-col border-r border-slate-300 bg-white">` | `<SidePane className="w-[30rem]">` |
| `<nav aria-label="…" className="w-72 shrink-0 overflow-auto border-r border-slate-300 bg-white py-2">` | `<SidePane as="nav" scroll aria-label="…" className="w-72 py-2">` |
| `<section className="flex min-w-0 flex-1 flex-col">`, `<div className="flex min-w-0 flex-1 flex-col bg-slate-50">` | `<MainPane as="section">`, `<MainPane>` |
| `<form className="min-h-0 flex-1 overflow-auto bg-slate-50 px-4 py-3" …>` | `<MainPane as="form" scroll padded …>` |
| `<div className="min-h-0 flex-1 overflow-auto px-4 py-3">` | `<ScrollArea className="px-4 py-3">` |
| `<form className="border-b border-slate-300 bg-slate-50 px-4 py-3" …>` | `<Panel as="form" …>` |
| `<div className="min-h-0 flex-1 overflow-auto bg-white">`, `<div className="min-h-0 flex-1 overflow-auto">` | `<ScrollArea>` |
| `<div className="flex … gap-2 border-b border-slate-200 px-3 py-2">` (Suche, Filter) | `<Bar>` |
| `<div className="flex items-center gap-3 border-b border-slate-300 bg-white px-4 py-2">` (Suchzeile) | `<Bar>` |
| `<div className="flex flex-wrap items-center gap-2 border-b border-slate-200 px-4 py-2">` (Zeile mit vielen Teilen) | `<Bar className="flex-wrap">` |
| `<form className="grid grid-cols-2 gap-x-2 gap-y-1.5 border-b border-slate-300 bg-slate-50 px-3 py-2" …>` (Suchformular als Raster) | `<Bar as="form" …><div className="grid w-full grid-cols-2 gap-x-2 gap-y-1.5">…</div></Bar>` |
| `<div className="flex items-center gap-2 border-t border-slate-… px-… py-1.5 …">` (Fusszeile) | `<Bar position="bottom">` |
| «Zurück» / «Weiter» mit «Seite x von y» | `<Pager …>`; ein Zähler («12 Adressen») bleibt als `<span>` davor |
| `<h2 className="mb-2 text-sm font-semibold text-slate-700">` | `<PaneTitle>` |
| `<h2 className="mr-2 text-sm font-semibold text-slate-700">` (in einer Zeile neben anderem) | `<PaneTitle className="mb-0 mr-2">` |
| `<div className="flex items-end gap-1 border-b border-slate-300 px-4 pt-3"><h2 …>{title}</h2><TabButton …/></div>` | `<TabBar title={title}>…</TabBar>` |
| `<h3 className="… border-b … font-semibold …">` + Inhalt | `<Section title="…">` |
| `<section aria-labelledby="…" className="mt-6 rounded border border-slate-300 bg-white">` mit Kopf `border-b border-slate-200 bg-slate-50 px-4 py-2` (Startseite: `CurrentNotices`) | `<Card as="section" aria-labelledby="…" className="mt-6 overflow-hidden">` mit `<CardHeader id="…" title="…" actions={…} />` |

Sonderfall DepartmentsPage (untereinander auf schmalem Fenster): `<Split className="flex-col lg:flex-row">`
und `<SidePane scroll className="max-h-56 w-full border-b lg:max-h-none lg:w-96 lg:border-b-0">`.

### 5.3 Meldungen

| Heute | Künftig |
|---|---|
| `<div role="alert" className="border-b border-red-200 bg-red-50 px-4 py-2 text-red-800">` | `<Banner tone="error" role="alert">` |
| `<div role="…" className="border-b border-amber-300 bg-amber-50 px-4 py-2 text-amber-900">` | `<Banner tone="warning" role="…">` |
| `<div role="…" className="flex items-center justify-between gap-4 border-b border-amber-300 bg-amber-50 px-4 py-2 text-amber-900"><p>…</p><button …>X</button></div>` | `<Banner tone="warning" role="…" action={<BannerAction …>X</BannerAction>}><p>…</p></Banner>` |
| dasselbe in Rot (`border-red-200 bg-red-50 text-red-800`) | `<Banner tone="error" role="…" action={…}>` |
| `<p role="status" className="border-b border-emerald-200 bg-emerald-50 px-4 py-1.5 text-sm text-emerald-900">` | `<Banner tone="success" role="status">` |
| `<button type="button" className="mt-1 text-xs font-medium underline" …>` in einer Meldung | `<BannerAction …>` |
| `<button type="button" className="text-xs font-medium underline" …>` in einer Meldung | `<BannerAction …>` (über `action`, wenn sie rechts steht) |
| `<p className="font-medium">`, `<p className="text-xs">`, `<ul className="mt-1 list-inside list-disc text-xs">` | unverändert |
| `rounded border border-red-200 bg-red-50 px-3 py-2 text-red-800` (Meldung im Inhalt, Dialog) | `<Banner tone="error" card>` |

Rolle (`alert`/`status`) und Wortlaut bleiben genau so, wie sie heute in der Maske stehen.

### 5.4 Formular

| Heute | Künftig |
|---|---|
| `<fieldset disabled={…} className="grid max-w-3xl grid-cols-[auto_1fr] items-start gap-x-3 gap-y-2 disabled:opacity-60">` | `<FormGrid as="fieldset" disabled={…} className="max-w-3xl">` |
| `<fieldset … className="grid max-w-3xl grid-cols-[auto_1fr_auto_6rem_auto_6rem] items-center gap-x-3 gap-y-2 disabled:opacity-60">` | `<FormGrid as="fieldset" … className="max-w-3xl grid-cols-[auto_1fr_auto_6rem_auto_6rem] items-center">` |
| `<div className="grid grid-cols-[auto_1fr] items-start gap-x-3 gap-y-2">` | `<FormGrid>` |
| `<div className="grid grid-cols-[9rem_1fr] content-start items-center gap-x-3 gap-y-1.5">` | `<FormGrid className="grid-cols-[9rem_1fr] content-start items-center gap-x-3 gap-y-1.5">` (eigene Abstände immer als Paar `gap-x-… gap-y-…`) |
| `<fieldset disabled={…} className="disabled:opacity-60">` | `<Fieldset disabled={…}>` |
| `<fieldset disabled={…} className="max-w-5xl space-y-5 disabled:opacity-60">` | `<Fieldset disabled={…} className="max-w-5xl space-y-5">` |
| `<input … className={inputClass} />` | `<TextInput … />` |
| `className={`${inputClass} max-w-64`}` | `className="max-w-64"` |
| `className={`${inputClass} w-28 shrink-0 text-right tabular-nums`}` (meist mit `inputMode`) | `<NumberInput className="w-28 shrink-0" inputMode="numeric" …>` (ohne Angabe `inputMode="decimal"`) |
| `className={`${inputClass} uppercase`}` | `<TextInput className="uppercase" …>` |
| `<input type="date" className={inputClass} …>` | `<TextInput type="date" …>` |
| `<input type="search" className={`${inputClass} max-w-xs`} …>` | `<SearchInput className="max-w-xs" …>` |
| Such- oder Filterfeld ohne `type="search"` (`placeholder="Suchen …"`) | `<SearchInput type="text" …>` – so verhält es sich wie bisher (ein Suchfeld vom Typ `search` leert sich im Browser mit Escape) |
| `<select … className={inputClass}>…</select>` | `<Select …>…</Select>` |
| `<textarea … className={`${inputClass} min-h-80 font-sans`} />` | `<Textarea className="min-h-80" … />` |
| `<label className="flex items-center gap-2 text-slate-800"><input type="checkbox" className="size-4 accent-brand-600" checked={x} onChange={(event) => f(event.target.checked)} />Text</label>` | `<Checkbox checked={x} onChange={(checked) => f(checked)}>Text</Checkbox>` |
| `<input type="checkbox" … aria-label="…" onChange={(event) => f(event.target.checked)} />` (ohne Beschriftung, Tabellenzelle) | `<Checkbox … aria-label="…" onChange={(checked) => f(checked)} />` |
| `ref` + `indeterminate` von Hand (AccessPage `BulkBox`) | `<Checkbox indeterminate={some} …>` |
| `<p className="mt-0.5 text-xs text-red-700">` | `<FieldError>` |
| `<p className="mb-1 text-xs text-red-700">` (Text **über** dem Feld oder der Tabelle) | `<FieldError className="mb-1">` |
| `<p className="mt-0.5 text-left text-xs text-red-700">` | `<FieldError className="text-left">` |
| `<p className="mt-0.5 text-xs text-slate-500">`, `… text-slate-600` | `<FieldHint>` |
| `<p className="mt-0.5 text-xs text-amber-800">` (Warnung am Feld) | `<FieldHint tone="warning">` |
| `<span className="whitespace-nowrap py-1 text-slate-700">Kennzeichen</span>` | `<Label>Kennzeichen</Label>` |
| `<label htmlFor="…" className="text-slate-700">Suche</label>` (in einer Zeile) | `<Label htmlFor="…">Suche</Label>` |
| `<label htmlFor="…" className="mb-1 block text-slate-700">` | `<Label htmlFor="…" stacked>` |
| `aria-invalid={fieldError('X') !== undefined}` | bleibt (oder gleichwertig `invalid={…}`) |
| `<button type="submit" hidden disabled={!canSave} />` | unverändert |

Achtung `Checkbox`: `onChange` meldet den neuen Zustand (`boolean`), nicht das Ereignis. Bleibt ein
`event.target.checked` stehen, meldet die Typprüfung den Fehler.

Achtung Breite: Eingabeelemente sind so breit wie ihr Platz (`w-full`), ausser `className` nennt
eine Breite (`w-28`, `w-auto`). `max-w-…` begrenzt nur. Heute steht in den Masken `w-28` neben dem
`w-full` aus `inputClass`; im erzeugten CSS gewinnt dabei `w-full`, die feste Breite wirkt also nicht.
Mit den Bausteinen wirkt sie. Nach dem Umstellen darum Zeilen mit zwei Feldern nebeneinander
(«Plz. / Ort», «Nr. / Abk.») ansehen: Das schmale Feld ist jetzt so schmal, wie es gemeint war.

### 5.5 Tabellen und Listen

| Heute | Künftig |
|---|---|
| `<table className="w-full border-collapse">` (auch mit `text-sm`, `bg-white`) | `<Table>` |
| `<table className="w-full table-fixed border-collapse">` | `<Table className="table-fixed">` |
| `<thead className="sticky top-0 bg-slate-100 text-left text-xs uppercase tracking-wide text-slate-600">` | `<TableHead>` |
| `<thead className="bg-slate-100 text-left text-xs uppercase tracking-wide text-slate-600">` (nicht haftend) | `<TableHead sticky={false}>` |
| `<th className={thClass}>` | `<Th>` |
| `<th className={`${thClass} w-28`}>` | `<Th className="w-28">` |
| `<th className={`${thClass} text-right`}>`, `… w-14 text-right` | `<Th numeric>`, `<Th className="w-14" numeric>` |
| `<th scope="col" className={`${thClass} w-28 text-center`}>` | `<Th scope="col" className="w-28 text-center">` |
| `<tr className={`border-b border-slate-200 ${isSelected ? 'bg-brand-50' : 'hover:bg-slate-50'}`}>` | `<Tr selected={isSelected}>` |
| `… ${item.isActive ? '' : 'text-slate-500'}` | `<Tr selected={isSelected} muted={!item.isActive}>` |
| `<tr onClick={…} className={`cursor-pointer border-b border-slate-200 ${…}`}>` | `<Tr selected={…} onClick={…}>` (weitere Eigenschaften wie `aria-current` bleiben) |
| `<tr className={`border-b border-slate-200 ${edit !== undefined ? 'bg-amber-50' : 'hover:bg-slate-50'}`}>` | `<Tr tone={edit !== undefined ? 'changed' : undefined}>` |
| `<tr className={`border-b border-slate-200 ${invalid ? 'bg-red-50' : ''}`}>` | `<Tr plain tone={invalid ? 'invalid' : undefined}>` |
| `<tr className="border-b border-slate-200 align-top">` (Zeile mit Eingabefeldern) | `<Tr plain className="align-top">` |
| `<td className="px-3 py-1.5">`, `<td className={tdClass}>` | `<Td>` |
| `<td className="px-3 py-1.5 tabular-nums">` | `<Td className="tabular-nums">` |
| `<td className="px-3 py-1.5 text-right tabular-nums">` | `<Td numeric>` |
| `<td className="px-2 py-1">`, `px-3 py-1` (enge Tabelle, Zellen mit Eingabefeldern) | `<Table dense>` und `<Td>` |
| `<td className="p-0"><button type="button" className="w-full px-3 py-1.5 text-left" aria-current={isSelected ? 'true' : undefined} onClick={…}>…</button></td>` | `<Td flush><CellButton selected={isSelected} onClick={…}>…</CellButton></Td>` |
| `<p className="px-4 py-3 text-slate-500">Lädt …</p>` | `<ListMessage loading>Lädt …</ListMessage>` |
| `<p className="px-4 py-3 text-slate-500">Noch kein … erfasst.</p>` (auch `px-4 py-2`, `px-3 py-3`, `px-3 py-2 text-sm`) | `<ListMessage>Noch kein … erfasst.</ListMessage>` |
| `<span className="text-slate-500">(ohne Namen)</span>` | `<span className="text-ink-subtle">(ohne Namen)</span>` |
| Zähler-Blase `rounded-full bg-amber-100 px-1.5 text-xs tabular-nums text-amber-800` | `<Badge tone="warning">` |
| `<span className="ml-2 text-xs text-amber-700">geändert</span>` | `<Badge tone="warning" className="ml-2">geändert</Badge>` |
| `<button className="text-xs font-medium text-red-700 underline disabled:…" …>Löschen</button>` in einer Zeile | `<LinkButton tone="danger" …>Löschen</LinkButton>` |

Zellabstände werden nicht mehr von Hand gesetzt: Standard oder `Table dense`. Die erste und die
letzte Zelle einer Zeile halten von selbst denselben Abstand zum Rand wie Werkzeugleiste, Meldungen,
`Bar` und Formular (16 px, auch in `dense`) – so stehen Liste und Formular auf einer Linie.

### 5.6 Übrige Farb- und Formklassen

Was nach 5.1–5.5 an Klassen übrig bleibt, wird nach dieser Tabelle ersetzt:

| Heute | Künftig |
|---|---|
| `text-slate-900`, `text-slate-800` | `text-ink` |
| `text-slate-700`, `text-slate-600` | `text-ink-muted` |
| `text-slate-500` | `text-ink-subtle` |
| `text-slate-400`, `text-slate-300` | `text-ink-disabled` (nur gesperrte Bedienelemente), sonst `text-ink-subtle` |
| `text-brand-900` (Titel) | `text-ink` |
| `text-brand-700` (Verweis) | bleibt, besser `LinkButton` |
| `text-white` | `text-ink-on-color` |
| `bg-white` | `bg-surface` |
| `bg-slate-50` | `bg-surface` (Bereich) oder `bg-surface-muted` (zurückgenommene Zeile, Gruppenzeile) |
| `bg-slate-100` | `bg-surface-muted` |
| `hover:bg-slate-50`, `hover:bg-slate-100` | `hover:bg-surface-hover` |
| `bg-slate-200`, `bg-slate-300` (Trennstrich) | `bg-line-strong` |
| `bg-slate-300` / `text-slate-500` an gesperrter Hauptaktion | entfällt – steckt in `Button`, `ToolbarButton` |
| `border-slate-300`, `border-slate-200`, `border-slate-100` zwischen Bereichen und Zeilen | `border-line` |
| `border-slate-300`, `border-slate-400` um ein Kästchen oder eine Schaltfläche | `border-line-strong` |
| `bg-brand-50` (Auswahl) | bleibt; `bg-brand-100` (Auswahl) → `bg-brand-50` |
| `bg-brand-600 … hover:bg-brand-700` von Hand | `Button variant="primary"` |
| `text-red-600`, `text-red-700`, `text-red-800` | `text-danger-text` |
| `bg-red-50` / `border-red-200` | `bg-danger-soft` / `border-danger-line` |
| `border-red-600` | `border-danger` (bei Eingabefeldern entfällt es: `invalid`) |
| `text-amber-700`, `text-amber-800`, `text-amber-900` | `text-warning-text` |
| `bg-amber-50`, `bg-amber-100` / `border-amber-300` | `bg-warning-soft` / `border-warning-line` |
| `text-emerald-900` / `bg-emerald-50` / `border-emerald-200` | `text-success-text` / `bg-success-soft` / `border-success-line` |
| `rounded` | `rounded-control` (Bedienelement) oder `rounded-card` (Karte) |
| `shadow-xs`, `shadow-sm` an eigenen Kästen | entfällt |
| `shadow-lg`, `shadow-xl` | `shadow-overlay` (Menü), `shadow-dialog` (Dialog) – nur für Überlagerungen |
| `accent-brand-600`, `size-4`, `h-4 w-4` an Kontrollkästchen | entfällt – `Checkbox` |
| `outline-none focus:border-brand-600 focus:ring-2 focus:ring-brand-100` | entfällt – Eingabebausteine |
| `focus-visible:outline-brand-600` | `focus-visible:outline-focus` |
| `disabled:opacity-60` am `fieldset` | entfällt |
| `text-xs font-semibold uppercase tracking-wide text-slate-600` (Zwischentitel) | `Section`, sonst `text-xs font-semibold uppercase tracking-wide text-ink-subtle` |

### 5.7 Vorgehen je Maske

1. Datei lesen; Anordnung und Reihenfolge festhalten (sie ändert sich nicht).
2. Import von `…/components/ui` ergänzen.
3. Örtliche Helfer und Klassenkonstanten nach 5.1 löschen; unbenutzte Importe (`ReactNode` …) entfernen.
4. Von aussen nach innen ersetzen: Rahmen und Werkzeugleiste (5.2), Meldungen (5.3), Formular (5.4),
   Tabellen (5.5), dann die übrigen Klassen (5.6).
5. Sinnbilder der Werkzeugleiste nach 4.2 setzen.
6. Prüfen:
   - `npx --no-install tsc --noEmit` im Ordner `web/` – keine Fehler in der Maske.
   - Keine festen Farben mehr:
     `grep -nE "(bg|text|border|ring|outline|accent|divide|decoration|shadow)-(slate|gray|zinc|neutral|stone|red|rose|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|pink|white|black)\b" Datei.tsx`
     liefert nichts.
   - Keine örtlichen Kopien mehr:
     `grep -nE "^(function|const) (ToolbarButton|Label|Field|TreeItem|TabButton|TextTab|ViewTab|Check|Flag|Section|RowButton|SmallButton)\b|^const (inputClass|thClass|tdClass|buttonClass|linkClass|labelClass|primaryButtonClass|readOnlyClass|toggleClass|rowHeaderClass)\b" Datei.tsx`
     liefert nichts.
   - Vergleich mit dem Stand davor: Alle Texte, `id`, `aria-*`, `role`, `title`, Handler und
     Bedingungen stehen noch da, in derselben Reihenfolge.

### 5.8 Notlösungen → Bausteine (Nachtrag nach der Umstellung)

Beim Umstellen fehlten einige Bausteine; die Masken hatten sich örtlich beholfen. Diese Stellen sind
ersetzt. Wer eine solche Notlösung noch findet oder neu schreiben will, nimmt den Baustein:

| Notlösung in der Maske | Baustein | Wo sie stand |
|---|---|---|
| `function TextTab`, `const toggleClass`, `function ViewTab`, Sprachknöpfe mit `role="tab"` oder `aria-pressed` | `SegmentedControl` (4.6) | Templates, TextBlocks, Contracts, MailTexts, Access, Departments, Items |
| Gezeichneter Punkt «erfasst» (`size-1.5 rounded-full …`), «–» für leer | `mark: 'filled' \| 'empty' \| 'error'` am Eintrag des `SegmentedControl` | dieselben |
| Umschalter im gesperrten `fieldset` (Nur-Leser konnten die Sprache nicht wechseln) | `SegmentedControl` an derselben Stelle – er ist kein Formularfeld | TextBlocks, MailTexts, Departments |
| `<h2 className="text-xs font-semibold uppercase tracking-wide text-ink-subtle">` in einer `Bar` | `<SectionTitle level={2} rule={false} className="mb-0">` | FilterTerms, TextBlocks, TextDocuments |
| `<Section className="col-span-2 … lg:col-span-4" title={<>Titel <span className="font-normal normal-case …">…</span></>} />` | `<SectionTitle className="mt-3" addon="…">Titel</SectionTitle>` | Employees |
| `<h3 className="mr-auto text-sm font-semibold text-ink">`, `<h3 className="mb-1 text-sm font-semibold text-ink-muted">` | `<PaneTitle level={3} className="mb-0 mr-auto">`, `<PaneTitle level={3} className="mb-1">` | Contracts, CalculationTemplates, Agency-Masken, CurrentNotices |
| `<Bar><h3>Titel</h3><Badge>…</Badge>…</Bar>` oder `<h3 className="border-b … px-4 py-2.5">` als Kopf einer Karte | `<CardHeader level={3} title=… addon=… actions=… />` | Addresses, Employees |
| `<fieldset className="… rounded-card border border-line px-3 py-2"><legend className="px-1 text-xs …">` | `<Fieldset framed legend="…" className="flex flex-wrap items-end gap-2">` | Employee- und VehicleLeaves |
| `<Card className="p-3">`, Innenabstand an Kindern einer Karte | `<Card padded>` | MailTexts, ItemPrices |
| `<label className="sr-only">`, `<Label className="font-semibold">` | `<Label srOnly>`, `<Label strong>` | FilterTerms, TextBlocks, TextDocuments, Types, Agencies |
| `<p className={cx('mt-1 text-xs', zuLang ? 'text-danger-text' : 'text-ink-subtle')}>` | `<FieldHint tone={zuLang ? 'error' : 'subtle'}>` | Contracts, MailTexts |
| Eigene `label`-Hülle um eine `Checkbox` mit zweiter Zeile | `<Checkbox hint="…">` | Banks |
| `<Checkbox className="min-h-8">`, `className="my-1.5"`, Hülle `<span className="flex h-8 items-center">` | `<Checkbox fieldHeight>` | Employees, Vehicles, Agency-Masken, ProjectChecklists |
| `className="font-mono"` an `TextInput`, `<Td className="font-mono text-xs">` | `<TextInput mono>`, `<Td mono small>` | Banks, Departments |
| `<Td><span className="text-ink-muted">…</span></Td>`, `<Td className="text-ink-muted">`, `<Td className="text-xs">` | `<Td muted>`, `<Td small>` | Salutations, Roles, Notices, Templates, TextBlocks, TextDocuments, CalculationTemplates, Addresses |
| `<th scope="row" className={rowHeaderClass}>`, `<tr className="… bg-surface-muted">` mit `th scope="rowgroup"`, Zelle `bg-warning/15` | `<RowHeader>`, `<Tr group>` mit `<RowHeader group>`, `<Td tone="changed">` | Access |
| `<Tr tabIndex={0} onKeyDown={…Enter/Leertaste…}>`; `Tr onClick` ohne `CellButton` (nur mit der Maus wählbar) | `<Tr focusable onClick={…}>` | Replacements; neu bedienbar: FilterTerms, Currency, Vat, TextBlocks, TextDocuments, Memberships, Types |
| `CellButton` ohne `selected` in einer gewählten Zeile | `CellButton selected={isSelected}` (`aria-current`) | Banks |
| `ListMessage` unter `Table dense` | `<ListMessage dense>` | Addresses, Customers, Departments, Leaves, Perioden, ItemPrices, ProjectChecklists, CalculationTemplates |
| Versatz Suchzeile (`Bar`, 16 px) gegen `Table dense` (8 px) | entfällt: `Table dense` hält den Rand von 16 px | alle Listen mit `dense` |
| Nummer vor dem Text eines `TreeItem` (`<span className="w-10 shrink-0 text-right text-xs tabular-nums …">`) | `<TreeItem leading={…}>` | FilterTerms, TextBlocks, TextDocuments, Contracts |
| Marke mit eigener Entfernen-Schaltfläche | `<Chip onRemove removeLabel>` | Addresses (TermPicker) |
| Trefferliste von Hand (`max-h-48 overflow-auto rounded-control border …` mit Knöpfen) | `ResultList`, `ResultItem`, `ResultMessage` | Customers (AddressPicker) |
| `<form className="w-[38rem] shrink-0 overflow-auto border-l border-line bg-surface px-4 py-3">` | `<SidePane as="form" side="right" scroll padded className="w-[38rem]">` | Items |
| `<Panel className="max-h-[65%] overflow-auto">` | `<Panel scroll>` | Banks |
| `<form>` mit einem `FormGrid` als einzigem Inhalt | `<FormGrid as="form" onSubmit={…}>` | ItemPrices (Preisabfrage) |
| `<Button variant="ghost" icon="close" …/>` zum Entfernen (nicht mehr rot) | `<Button variant="ghost-danger" icon="close" title=… aria-label=… />` | ProjectChecklists |
| `Banner tone="info"` für einen sachlichen Hinweis ohne Zustand | `<Banner tone="neutral">` | Agency-Masken |
| «F», «K», «U», «Liste», «1. Liste», «Formatierung entfernen» als Text in der Editorleiste | `Icon` `bold` … `clearFormat` | RichTextEditor |

## 6. Was nicht wandern darf

Die Benutzer sollen nichts Neues lernen. Beim Umstellen bleibt darum **unverändert**:

- Menüstruktur und Reihenfolge der Menüeinträge; die Registerkarten der Masken.
- Reihenfolge und Beschriftung der Schaltflächen der Werkzeugleiste, samt Trennern an denselben
  Stellen. «Speichern» bleibt die Hauptaktion; es kommt keine Schaltfläche dazu und keine weg.
- Anordnung Liste/Formular (links/rechts, oben/unten), Breiten der Spalten, Reihenfolge der
  Bereiche, Registerkarten innerhalb der Maske und ihre Reihenfolge.
- Reihenfolge und Beschriftung der Felder, Spalten der Tabellen und ihre Reihenfolge, Platzhalter.
- Tastenkürzel (Ctrl+S; Enter im Feld speichert über die verborgene Absende-Schaltfläche), Tab-Reihenfolge.
- Wortlaut aller Meldungen, Rückfragen (`window.confirm`) und Statustexte («Lädt …», «Speichert …»,
  «Nur Lesen», «Nicht gespeicherte Änderungen»).
- Verhalten und Logik: Zustand, Abfragen und Änderungen (`useQuery`, `useMutation`), Rechteprüfung,
  Prüfungen der Eingabe, Fokussteuerung, `onDirtyChange`, `beforeunload`. Keine Zeile davon wird angefasst.
- Zugänglichkeit: jedes `role`, `aria-*`, `htmlFor`/`id`, `aria-label`, `title` bleibt; Listen bleiben
  mit der Tastatur wählbar (`CellButton`); der Fokus bleibt sichtbar. Nichts davon wird schlechter.

Erlaubt und erwünscht ist nur: dasselbe an derselben Stelle – in neuem Aussehen.

## 7. Was eine Maske nach der Umstellung nicht mehr enthalten darf

- Örtliche Kopien von Werkzeugleiste, Schaltfläche, `Label`, `Field`, Eingabeklassen, Tabellenklassen,
  Baum-Eintrag, Registerkarte, Kontrollkästchen (Liste in 5.1).
- Feste Grau- und Farbklassen (`slate`, `gray`, `red`, `amber`, `emerald`, `white`, `black` …) statt
  der benannten Werte; Farbwerte in eckigen Klammern (`bg-[#…]`) oder in `style`.
- Eigene Ränder, Radien, Schatten, Fokusrahmen oder Innenabstände an Eingabefeldern, Schaltflächen
  und Tabellenzellen; `rounded` ohne Namen; `shadow-…` ausserhalb von Überlagerungen.
- `disabled:opacity-…` an Formularen.
- Eigene SVG, Bilder, Schriften; Zeichen als Sinnbild («×», «▸», «▾», «•») – dafür gibt es `Icon`.
- Importe aus einzelnen Dateien von `components/ui` statt vom Einstiegspunkt; Importe von
  `features/auth/authStyles`.
- Eine Schriftgrösse ausserhalb der Tabelle in Abschnitt 1.

Fehlt ein Baustein oder eine Eigenschaft, wird `components/ui` ergänzt und dieses Dokument
nachgeführt – die Maske behilft sich nicht mit eigenen Klassen.
