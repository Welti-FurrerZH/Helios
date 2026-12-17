import { useCallback, useState } from 'react'
import { useAuth } from '../../../auth/authContext'

// Zuletzt gewählter Lagerkunde je Maske und Benutzer im Browser (Entwurf Teil 2 2.12; Ersatz für den
// festen Vorgabewert `%COMPANYDEPARTMENT%` des Originals). Gemerkt wird nur die Id; ob es den
// Lagerkunden noch gibt und ob der Benutzer ihn sehen darf, prüft die Maske an ihrer Liste.

const storagePrefix = 'helios.wms.lastClient'

function read(key: string): string | null {
  try {
    const value = window.localStorage.getItem(key)
    return value === null || value === '' ? null : value
  } catch {
    // Speicher gesperrt (z. B. privates Fenster): ohne Vorgabe weiter.
    return null
  }
}

function write(key: string, value: string | null) {
  try {
    if (value === null) {
      window.localStorage.removeItem(key)
    } else {
      window.localStorage.setItem(key, value)
    }
  } catch {
    // Nicht gemerkt; die Maske arbeitet trotzdem.
  }
}

/**
 * Liefert den zuletzt in der Maske `screenKey` gewählten Lagerkunden und eine Funktion, die die Wahl
 * setzt und merkt. Der Schlüssel enthält Firma und Benutzer der Sitzung.
 */
export function useLastClient(screenKey: string): [string | null, (id: string | null) => void] {
  const { session } = useAuth()
  const key = `${storagePrefix}.${session?.companyId ?? '-'}.${session?.userName ?? '-'}.${screenKey}`
  const [state, setState] = useState<{ key: string; value: string | null }>(() => ({ key, value: read(key) }))
  // Wechselt die Sitzung (anderer Benutzer), gilt dessen gemerkte Wahl.
  const current = state.key === key ? state.value : read(key)
  if (state.key !== key) {
    setState({ key, value: current })
  }
  const set = useCallback(
    (id: string | null) => {
      write(key, id)
      setState({ key, value: id })
    },
    [key],
  )
  return [current, set]
}
