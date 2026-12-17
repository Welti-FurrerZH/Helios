// Erkennt einen Scan, der während einer Rückfrage eintrifft (Entwurf «Scanner-App» 8.5: «Bitte zuerst die Frage
// beantworten»). Der Scanner tippt wie eine Tastatur, nur viel schneller als ein Mensch, und schliesst mit Enter oder
// Tab ab. Ohne diese Erkennung würde ein Enter des Scanners eine Rückfrage beantworten oder ein Code in die Mengen-
// Eingabe geschrieben.

/** Höchster Abstand zwischen zwei Tasten eines Scans. */
export const burstGapMs = 50

/** So viele schnelle Tasten machen einen Scan aus. */
export const scanMinKeys = 3

export interface KeyBurst {
  /** Tasten in Folge mit höchstens `burstGapMs` Abstand. */
  count: number
  /** Zeitpunkt der letzten Taste. */
  last: number
  /** Inhalt der Eingabe vor der ersten Taste der Folge (zum Zurücksetzen). */
  snapshot: string
}

/** Nimmt eine Zeichentaste auf: neue Folge nach einer Pause, sonst die laufende verlängern. */
export function nextBurst(burst: KeyBurst | null, now: number, value: string): KeyBurst {
  if (burst === null || now - burst.last > burstGapMs) {
    return { count: 1, last: now, snapshot: value }
  }
  return { count: burst.count + 1, last: now, snapshot: burst.snapshot }
}

/** Enter oder Tab schliesst einen Scan ab, wenn kurz davor genügend schnelle Tasten kamen. */
export function isScanEnd(burst: KeyBurst | null, now: number): boolean {
  return burst !== null && burst.count >= scanMinKeys && now - burst.last <= burstGapMs * 2
}

/** Taste, die einen Scan abschliesst (Profil «Tastatur» mit Enter, manche Geräte mit Tab). */
export const isScanTerminator = (key: string): boolean => key === 'Enter' || key === 'Tab'

/** Zeichentaste ohne Zusatztaste (Strg, Alt, Meta). */
export function isCharacterKey(event: Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'altKey' | 'metaKey'>): boolean {
  return event.key.length === 1 && !event.ctrlKey && !event.altKey && !event.metaKey
}
