import { useCallback, useEffect, useRef, useState } from 'react'
import { isIdle } from './scannerApi'
import { chooseEntryScript, isNewVersion, moduleScriptSources, versionCheckIntervalMs, versionCheckMinGapMs } from './versionCheck'

// WR-S52: beim Seitenwechsel und alle 10 Minuten `scanner.html` neu lesen (am Cache vorbei) und den Namen des
// Einstiegsskripts vergleichen; weicht er ab, nach der laufenden Anfrage neu laden («Neue Version wird geladen»).

function ownEntryScript(): string | null {
  const sources = Array.from(document.querySelectorAll<HTMLScriptElement>('script[type="module"][src]'), (script) => script.getAttribute('src') ?? '')
  return chooseEntryScript(sources.filter((source) => source !== ''))
}

async function servedEntryScript(): Promise<string | null> {
  const response = await fetch(new URL('scanner.html', window.location.href), { cache: 'no-store', credentials: 'same-origin' })
  if (!response.ok) {
    return null
  }
  return chooseEntryScript(moduleScriptSources(await response.text()))
}

/** Liefert `check` (für den Seitenwechsel) und `reloading`. `mayReload` meldet, ob gerade keine Rückfrage offen ist. */
export function useVersionCheck(mayReload: () => boolean): { check: () => void; reloading: boolean } {
  const [reloading, setReloading] = useState(false)
  const own = useRef<string | null>(null)
  const lastCheck = useRef(0)
  const running = useRef(false)

  useEffect(() => {
    own.current = ownEntryScript()
  }, [])

  const run = useCallback(async (force: boolean) => {
    const now = Date.now()
    if (running.current || own.current === null || (!force && now - lastCheck.current < versionCheckMinGapMs)) {
      return
    }
    running.current = true
    lastCheck.current = now
    try {
      if (isNewVersion(own.current, await servedEntryScript())) {
        setReloading(true)
      }
    } catch {
      // Ohne Netz bleibt die laufende Version; die nächste Prüfung folgt.
    } finally {
      running.current = false
    }
  }, [])

  useEffect(() => {
    const timer = window.setInterval(() => void run(true), versionCheckIntervalMs)
    return () => window.clearInterval(timer)
  }, [run])

  // Neu laden, sobald keine Anfrage läuft und keine Rückfrage offen ist; die Scanlisten liegen auf dem Server.
  const mayReloadRef = useRef(mayReload)
  useEffect(() => {
    mayReloadRef.current = mayReload
  }, [mayReload])

  useEffect(() => {
    if (!reloading) {
      return undefined
    }
    const timer = window.setInterval(() => {
      if (isIdle() && mayReloadRef.current()) {
        window.clearInterval(timer)
        window.location.reload()
      }
    }, 500)
    return () => window.clearInterval(timer)
  }, [reloading])

  const check = useCallback(() => void run(false), [run])
  return { check, reloading }
}
