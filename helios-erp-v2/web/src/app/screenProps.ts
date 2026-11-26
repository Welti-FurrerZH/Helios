/**
 * Anfrage an eine Maske, einen bestimmten Datensatz zu zeigen oder eine Aktion zu beginnen
 * (Geschäftskern-Vertrag 5, V-04; die Aktionen der Geschäftsmasken stehen im Vertrag 2.8).
 * Eine Maske schickt sie mit `openScreen` an eine andere, der Rahmen stellt sie der Zielmaske über
 * `ScreenProps.request` zu. Die Zielmaske wertet sie mit `useScreenRequest` aus.
 */
export interface ScreenRequest {
  /** Id des Datensatzes, den die Maske zeigen soll. */
  recordId?: string
  /**
   * Was die Maske tun soll, z. B. `'new'`, `'newFromQuotation'`, `'newForCustomer'` (Vertrag 2.8).
   * Ohne Angabe zeigt sie den Datensatz `recordId`. Eine Aktion, die sie nicht kennt, übergeht sie.
   */
  action?: string
  /** Angaben zur Aktion, z. B. `{ quotationId }`. Die Zielmaske prüft sie selbst. */
  payload?: Record<string, unknown>
  /**
   * Vergibt der Rahmen: bei jedem Aufruf von `openScreen` mit Anfrage eine neue, grössere Zahl.
   * Dieselbe Zahl heisst dieselbe Anfrage; die Maske führt sie nur einmal aus.
   */
  nonce: number
}

/**
 * Ergebnis von `openScreen`. Nur bei `'opened'` wechselt die Registerkarte und kommt die Anfrage an.
 * Sonst bleibt alles, wie es war, und der Aufrufer meldet es dem Benutzer.
 */
export type OpenScreenResult =
  /** Registerkarte geöffnet oder aktiviert, Anfrage zugestellt. */
  | 'opened'
  /** Keine gebaute Maske mit diesem Schlüssel (im Menü «folgt» oder gar nicht vorhanden). */
  | 'unknown'
  /** Das Menü gibt die Maske diesem Benutzer nicht frei (Rechte) oder ist noch nicht geladen. */
  | 'denied'

/** Öffnet oder aktiviert die Registerkarte einer Maske, auf Wunsch mit einer Anfrage an sie. */
export type OpenScreen = (screenKey: string, request?: Omit<ScreenRequest, 'nonce'>) => OpenScreenResult

/** Eigenschaften, die jede Maske vom Rahmen erhält. */
export interface ScreenProps {
  /** Die Maske ist die sichtbare Registerkarte. Nur dann reagiert sie auf Tastenkürzel wie Ctrl+S. */
  active: boolean
  /**
   * Die Maske meldet dem Rahmen, ob sie nicht gespeicherte Eingaben enthält. Der Rahmen fragt
   * damit vor dem Schliessen der Registerkarte und vor dem Abmelden nach.
   */
  onDirtyChange?: (dirty: boolean) => void
  /**
   * Letzte Anfrage an diese Maske, solange die Maske eingehängt ist; sonst `undefined`. Masken, die
   * keine Anfragen annehmen, beachten sie nicht. Auswerten mit `useScreenRequest`.
   */
  request?: ScreenRequest
  /**
   * Öffnet eine andere Maske (oder diese selbst) mit einem Datensatz, z. B.
   * `openScreen?.('Order', { recordId })`. Das Ergebnis sagt, ob es geklappt hat.
   */
  openScreen?: OpenScreen
}
