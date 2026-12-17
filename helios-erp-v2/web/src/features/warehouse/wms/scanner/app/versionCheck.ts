// Version der App (WR-S52): Die App vergleicht den Namen ihres Einstiegsskripts mit dem im aktuellen `scanner.html`.
// Nach jedem Bau trägt das Skript einen neuen Namen (`/assets/scanner-‹Prüfsumme›.js`); weicht er ab, lädt die App neu.
// Ersetzt die APK-Versionsdatei und den Download des Originals (`LoginViewModel.cs:122-145`, W-S04).

/** Alle 10 Minuten prüfen (WR-S52). */
export const versionCheckIntervalMs = 10 * 60 * 1000

/** Beim Seitenwechsel höchstens so oft. */
export const versionCheckMinGapMs = 30 * 1000

/** Quellen der Modul-Skripte eines HTML-Texts, in der Reihenfolge des Dokuments. */
export function moduleScriptSources(html: string): string[] {
  const sources: string[] = []
  for (const match of html.matchAll(/<script\b([^>]*)>/gi)) {
    const attributes = match[1] ?? ''
    if (!/\btype\s*=\s*["']?module["']?/i.test(attributes)) {
      continue
    }
    const source = /\bsrc\s*=\s*["']([^"']+)["']/i.exec(attributes)?.[1]
    if (source) {
      sources.push(source)
    }
  }
  return sources
}

/**
 * Einstiegsskript unter den Modul-Skripten: das der Scanner-App (`scanner` im Namen); Hilfsskripte der
 * Entwicklungsumgebung (`/@vite/…`) zählen nicht. Ohne Treffer das letzte übrige, sonst `null`.
 */
export function chooseEntryScript(sources: readonly string[]): string | null {
  const own = sources.filter((source) => !source.startsWith('/@'))
  return own.find((source) => source.toLowerCase().includes('scanner')) ?? own.at(-1) ?? null
}

/** Neue Version: beide Namen bekannt und verschieden. */
export function isNewVersion(current: string | null, served: string | null): boolean {
  return current !== null && served !== null && current !== served
}
