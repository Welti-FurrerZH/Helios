import { type Query, useQuery, useQueryClient } from '@tanstack/react-query'
import { type ReactNode, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { ApiError, onUnauthorized } from '../../lib/api'
import { authApi, type LoginInput, type SessionInfo, sessionQueryKey } from './authApi'
import { AuthContext, type AuthContextValue } from './authContext'

// Hält die Sitzung für die ganze Oberfläche. Die Wahrheit liegt bei der API (HttpOnly-Cookie);
// hier wird nur das Ergebnis von «GET /auth/session» zwischengespeichert.
//
// Drei Dinge werden unterschieden:
// - Abmeldung und Benutzerwechsel: Masken und zwischengespeicherte Daten werden verworfen.
// - Sitzungsverlust (Ablauf, 401, Abmeldung in einem anderen Browserfenster): Die Masken des
//   Benutzers bleiben mit ihren Eingaben bestehen und werden nur gesperrt, bis er sich erneut
//   anmeldet (`reauthRequired`).
// - Neue Angaben zur selben Sitzung (Ablaufzeit, Rechte): werden einfach übernommen.

/** Wer ist angemeldet? Wechselt dieser Wert, gehören die zwischengespeicherten Daten jemand anderem. */
const identityOf = (session: SessionInfo | null): string | null => (session ? `${session.companyId}\n${session.userName}` : null)

/** Abfragen unter «auth» (Sitzung, Firmenliste) sind nicht benutzerbezogen. */
const isUserData = (cached: Query): boolean => cached.queryKey[0] !== 'auth'

/** Abfragen des Benutzers, die scheiterten, weil die Sitzung fehlte. */
const failedWithoutSession = (cached: Query): boolean =>
  isUserData(cached) && cached.state.status === 'error' && cached.state.error instanceof ApiError && cached.state.error.status === 401

/** Name des Kanals, über den sich die Browserfenster An- und Abmeldungen mitteilen. */
const authChannelName = 'helios-auth'

/** Frühestens so lange nach einer Antwort wird die Sitzung zum Ablauf erneut geprüft (gegen Dauerabfragen). */
const minRecheckDelayMs = 5_000
/** Abstand der Wiederholungen, solange die Prüfung scheitert (z. B. Server nicht erreichbar). */
const failedRecheckDelayMs = 30_000
/** Obergrenze von `setTimeout`. */
const maxTimerDelayMs = 2_000_000_000

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()

  const query = useQuery({
    queryKey: sessionQueryKey,
    queryFn: async (): Promise<SessionInfo | null> => {
      try {
        return await authApi.session()
      } catch (failure) {
        // 401 heisst hier schlicht «nicht angemeldet».
        if (failure instanceof ApiError && failure.status === 401) {
          return null
        }
        throw failure
      }
    },
    staleTime: 60_000,
    // Bemerkt beim Zurückkehren ins Fenster, wenn die Sitzung inzwischen beendet wurde.
    refetchOnWindowFocus: true,
  })
  const { refetch } = query

  const liveSession = query.data ?? null

  // `owner`: zuletzt bekannte Sitzung des Benutzers, dem die offenen Masken und die
  // zwischengespeicherten Daten gehören. `ending`: Er hat sich abgemeldet oder gibt seine
  // gesperrten Masken auf – nur dann darf ein Ende der Sitzung alles verwerfen.
  const [owner, setOwner] = useState<SessionInfo | null>(null)
  const [ending, setEnding] = useState(false)
  const ownerIdentity = identityOf(owner)

  // Wem die Oberfläche nach dem Stand der API gehören soll. Ist die Sitzung weg, ohne dass der
  // Benutzer sie beendet hat, bleibt es der bisherige Benutzer.
  const targetIdentity = liveSession ? identityOf(liveSession) : ending ? null : ownerIdentity

  // Bei Abmeldung und Benutzerwechsel werden alle zwischengespeicherten Daten verworfen, damit
  // nichts vom vorherigen Benutzer übrig bleibt. Solange das nicht geschehen ist, gilt die Sitzung
  // nach aussen als «lädt»: So sind die Masken des vorherigen Benutzers bereits abgebaut, wenn der
  // Cache geleert wird, und die des neuen noch nicht aufgebaut.
  const switching = targetIdentity !== ownerIdentity
  const reauthRequired = !switching && liveSession === null && owner !== null

  const wasReauthRequired = useRef(false)
  useLayoutEffect(() => {
    if (switching) {
      queryClient.removeQueries({ predicate: isUserData })
      queryClient.getMutationCache().clear()
      setOwner(liveSession)
      setEnding(false)
    } else if (liveSession !== null && liveSession !== owner) {
      // Neue Angaben zur Sitzung desselben Benutzers.
      setOwner(liveSession)
    } else if (ending && liveSession === null) {
      // Es gab nichts (mehr) zu beenden.
      setEnding(false)
    }

    // Derselbe Benutzer ist nach einem Sitzungsverlust wieder angemeldet: Was mangels Sitzung nicht
    // geladen werden konnte, wird nachgeholt. Erfolgreich Geladenes bleibt unberührt, damit keine
    // Maske ihre Eingaben mit neu geladenen Daten überschreibt.
    if (wasReauthRequired.current && !switching && liveSession !== null) {
      void queryClient.invalidateQueries({ predicate: failedWithoutSession })
    }
    wasReauthRequired.current = reauthRequired
  }, [switching, reauthRequired, liveSession, owner, ending, queryClient])

  // Ein 401 irgendeines Aufrufs: Sitzung neu prüfen. Ist sie weg, wird die Oberfläche gesperrt.
  useEffect(
    () =>
      onUnauthorized(() => {
        if (queryClient.getQueryData(sessionQueryKey)) {
          void queryClient.invalidateQueries({ queryKey: sessionQueryKey })
        }
      }),
    [queryClient],
  )

  // Zum Ablauf die Sitzung neu prüfen, damit ein verlassener Bildschirm keine Daten mehr zeigt.
  // Gerechnet wird mit der Restzeit, die der Server genannt hat, ab dem Eintreffen seiner Antwort –
  // die Uhr des Arbeitsplatzes muss dazu nicht stimmen. Jede neue Antwort stellt die Uhr neu: Die
  // Sitzung verlängert sich durch die Arbeit mit der API, die Prüfung selbst verlängert sie nicht.
  const hasSession = liveSession !== null
  const expiresInSeconds = liveSession?.expiresInSeconds
  const expiresAt = liveSession?.expiresAt
  const { dataUpdatedAt, errorUpdatedAt, isError: lastCheckFailed } = query
  useEffect(() => {
    if (!hasSession) {
      return undefined
    }
    let delay: number
    if (lastCheckFailed) {
      delay = failedRecheckDelayMs
    } else {
      const sinceResponse = Math.max(0, Date.now() - dataUpdatedAt)
      const remaining =
        typeof expiresInSeconds === 'number' && Number.isFinite(expiresInSeconds) ? expiresInSeconds * 1_000 - sinceResponse
        : // Antwort ohne Restzeit (ältere API): Ablaufzeitpunkt gegen die eigene Uhr.
          Date.parse(expiresAt ?? '') - Date.now()
      if (Number.isNaN(remaining)) {
        return undefined
      }
      delay = Math.min(Math.max(remaining + 1_000, minRecheckDelayMs), maxTimerDelayMs)
    }
    const timer = window.setTimeout(() => void refetch(), delay)
    return () => window.clearTimeout(timer)
    // `errorUpdatedAt` gehört dazu, damit nach jeder gescheiterten Prüfung die nächste angesetzt wird.
  }, [hasSession, expiresInSeconds, expiresAt, dataUpdatedAt, errorUpdatedAt, lastCheckFailed, refetch])

  // An- und Abmeldungen in anderen Browserfenstern: Sie betreffen dasselbe Sitzungs-Cookie.
  // Wer eine Mitteilung erhält, prüft die Sitzung neu; mitgeteilt wird nur, dass sich etwas geändert hat.
  const channelRef = useRef<BroadcastChannel | null>(null)
  useEffect(() => {
    if (typeof BroadcastChannel === 'undefined') {
      // Browser ohne BroadcastChannel: Es bleibt bei der Prüfung beim Zurückkehren ins Fenster.
      return undefined
    }
    let channel: BroadcastChannel
    try {
      channel = new BroadcastChannel(authChannelName)
    } catch {
      return undefined
    }
    channelRef.current = channel
    // Eine bereits laufende Prüfung kann noch den Stand von vorher liefern; darum neu beginnen.
    channel.onmessage = () => void refetch()
    return () => {
      channelRef.current = null
      channel.close()
    }
  }, [refetch])

  const announce = useCallback((event: 'signed-in' | 'signed-out') => {
    try {
      channelRef.current?.postMessage({ event })
    } catch {
      // Ohne Mitteilung bemerken es die anderen Fenster beim nächsten Zurückkehren oder Aufruf.
    }
  }, [])

  // Beim Zurückkehren ins Fenster prüfen, ob die Sitzung noch dieselbe ist.
  useEffect(() => {
    const onFocus = () => {
      const lastChecked = queryClient.getQueryState(sessionQueryKey)?.dataUpdatedAt ?? 0
      // «focus» kommt oft mehrmals kurz nacheinander; eine laufende Prüfung genügt.
      if (Date.now() - lastChecked > 2_000) {
        void refetch({ cancelRefetch: false })
      }
    }
    window.addEventListener('focus', onFocus)
    return () => window.removeEventListener('focus', onFocus)
  }, [queryClient, refetch])

  const signIn = useCallback(
    async (input: LoginInput) => {
      const session = await authApi.login(input)
      // Eine noch laufende Sitzungsabfrage darf das Ergebnis der Anmeldung nicht überschreiben.
      await queryClient.cancelQueries({ queryKey: sessionQueryKey })
      queryClient.setQueryData<SessionInfo | null>(sessionQueryKey, session)
      announce('signed-in')
      return session
    },
    [queryClient, announce],
  )

  const reauthenticate = useCallback(
    (password: string) => {
      if (!owner) {
        return Promise.reject(new Error('Es gibt keine Sitzung, die fortgesetzt werden könnte.'))
      }
      // Meldet die API dabei einen anderen Benutzer oder eine andere Firma, greift der Benutzerwechsel oben.
      return signIn({ userName: owner.userName, password, companyId: owner.companyId })
    },
    [owner, signIn],
  )

  const signOut = useCallback(async () => {
    // Vor dem Aufruf vermerken: Endet die Sitzung jetzt, ist das eine Abmeldung und kein Sitzungsverlust.
    setEnding(true)
    try {
      await authApi.logout()
    } catch (failure) {
      // 401: Die Sitzung war bereits beendet. Alles andere: Abmeldung nicht bestätigt, Sitzung besteht weiter.
      if (!(failure instanceof ApiError && failure.status === 401)) {
        setEnding(false)
        throw failure
      }
    }
    await queryClient.cancelQueries({ queryKey: sessionQueryKey })
    queryClient.setQueryData<SessionInfo | null>(sessionQueryKey, null)
    announce('signed-out')
  }, [queryClient, announce])

  const discardSession = useCallback(() => {
    // Nur nach einem Sitzungsverlust; eine laufende Sitzung endet über «Abmelden».
    if (!queryClient.getQueryData(sessionQueryKey)) {
      setEnding(true)
    }
  }, [queryClient])

  const refreshSession = useCallback(async () => {
    const result = await refetch()
    return !result.isError
  }, [refetch])

  const session = switching ? null : (liveSession ?? owner)
  const status: AuthContextValue['status'] =
    query.isPending || switching ? 'loading'
    : query.data === undefined && query.isError ? 'error'
    : 'ready'
  const error = status === 'error' ? query.error : null

  const value = useMemo<AuthContextValue>(
    () => ({
      status,
      error,
      session,
      reauthRequired,
      // Wie im Altsystem ersetzt das Kennzeichen «Administrator» die Rechte der Rolle nicht.
      hasPermission: (permission) => session !== null && session.permissions.includes(permission),
      signIn,
      reauthenticate,
      signOut,
      discardSession,
      refreshSession,
    }),
    [status, error, session, reauthRequired, signIn, reauthenticate, signOut, discardSession, refreshSession],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}
