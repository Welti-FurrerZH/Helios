import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps, ScreenRequest } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import { cx, Screen, ScreenTitle, TabBar, TabButton, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus } from '../../../components/ui'
import { useAuth } from '../../auth/authContext'
import { confirmDiscard } from '../../quotation/offers/offerDrafts'
import { type FeedbackJump, feedbackPermissions, type FeedbackTabProps } from './feedbackApi'
import { HoursTab } from './hours/HoursTab'
import { PositionReportTab } from './positions/PositionReportTab'

// Maske «Auftragsdetail rückmelden» (Menüschlüssel `PostOrderDetail`; Entwurf Rückmeldung 2.5). Sie fasst
// zwei Masken des Originals als Reiter zusammen (A-Rm-01): «Auftragsdetail» (Material, «Menge Amort.»,
// Druck «Amortisation Packmaterial»; im Original die Maske im Menü) und «Arbeitszeiten» (Stunden und
// Kilometer je Etappe und Ressource; im Original die Maske «Auftragsrückmeldung»).
//
// Werkzeugleiste wie im Original: Speichern (Ctrl+S), Drucken, Aktualisieren, Suchen (F3). «Neu»
// entfällt: Es war im Original ohne Wirkung (W-Rm-01). Die Reiter melden ihre Aktionen hier an
// (`FeedbackTabProps`); gespeichert, gedruckt, aktualisiert und gesucht wird im sichtbaren Reiter.
// Ein Wechsel des Reiters fragt bei ungespeicherten Eingaben nach und verwirft sie.
//
// Andere Masken springen mit `openScreen('PostOrderDetail', { payload: { orderId, taskId } })` hierher;
// zusätzlich gelten `orderNumber`, `taskNumber` und `tab: 'hours'` (sonst Reiter «Auftragsdetail»).

type TabKey = 'positions' | 'hours'

const tabKeys: readonly TabKey[] = ['positions', 'hours']

/** Aktionen, die ein Reiter angemeldet hat. */
interface TabHandlers {
  save?: () => Promise<boolean>
  print?: () => void
  refresh?: () => void
  search?: () => void
  discard?: () => void
}

type TabRegistration = Pick<FeedbackTabProps, 'onDirtyChange' | 'onBusyChange' | 'registerSave' | 'registerPrint' | 'registerRefresh' | 'registerSearch' | 'registerDiscard'>

const noFlags: Record<TabKey, boolean> = { positions: false, hours: false }

/** Liest die Anfrage des Rahmens; `null`, wenn sie nichts nennt, was die Maske zeigen kann. */
function jumpOf(request: ScreenRequest): { tab: TabKey; jump: FeedbackJump } | null {
  if (request.action !== undefined && request.action !== 'positions' && request.action !== 'hours') {
    return null
  }
  const payload = request.payload ?? {}
  const text = (key: string): string | null => {
    const value = payload[key]
    return typeof value === 'string' && value !== '' ? value : null
  }
  const number = (key: string): number | null => {
    const value = payload[key]
    return typeof value === 'number' && Number.isInteger(value) && value > 0 ? value : null
  }
  const jump: FeedbackJump = {
    nonce: request.nonce,
    orderId: text('orderId') ?? (request.recordId !== undefined && request.recordId !== '' ? request.recordId : null),
    taskId: text('taskId'),
    orderNumber: number('orderNumber'),
    taskNumber: number('taskNumber'),
  }
  if (jump.orderId === null && jump.taskId === null && jump.orderNumber === null) {
    return null
  }
  return { tab: request.action === 'hours' || payload.tab === 'hours' ? 'hours' : 'positions', jump }
}

export function PostOrderDetailPage({ active, onDirtyChange, request }: ScreenProps) {
  const { hasPermission } = useAuth()
  const readOnly = !hasPermission(feedbackPermissions.edit)

  const [tab, setTab] = useState<TabKey>('positions')
  // Der Reiter «Arbeitszeiten» wird erst eingehängt, wenn er gebraucht wird, und bleibt dann bestehen.
  const [hoursMounted, setHoursMounted] = useState(false)
  const [dirty, setDirty] = useState(noFlags)
  const [busy, setBusy] = useState(noFlags)
  const [saving, setSaving] = useState(false)
  const [jumps, setJumps] = useState<Record<TabKey, FeedbackJump | null>>({ positions: null, hours: null })
  const handlers = useRef<Record<TabKey, TabHandlers>>({ positions: {}, hours: {} })

  /** Was die Reiter beim Rahmen anmelden; bleibt über die Lebenszeit der Maske dasselbe. */
  const registration = useMemo(() => {
    const of = (key: TabKey): TabRegistration => ({
      onDirtyChange: (value) => setDirty((current) => (current[key] === value ? current : { ...current, [key]: value })),
      onBusyChange: (value) => setBusy((current) => (current[key] === value ? current : { ...current, [key]: value })),
      registerSave: (save) => {
        handlers.current[key].save = save
      },
      registerPrint: (print) => {
        handlers.current[key].print = print
      },
      registerRefresh: (refresh) => {
        handlers.current[key].refresh = refresh
      },
      registerSearch: (search) => {
        handlers.current[key].search = search
      },
      registerDiscard: (discard) => {
        handlers.current[key].discard = discard
      },
    })
    return { positions: of('positions'), hours: of('hours') }
  }, [])

  const isDirty = dirty.positions || dirty.hours
  const canSave = !readOnly && dirty[tab] && !saving && !busy[tab]
  const canPrint = tab === 'positions'

  /** Verwirft die ungespeicherten Eingaben beider Reiter (nach der Nachfrage). */
  const discardAll = () => {
    for (const key of tabKeys) {
      if (dirty[key]) {
        handlers.current[key].discard?.()
      }
    }
  }

  const showTab = (next: TabKey) => {
    setTab(next)
    if (next === 'hours') {
      setHoursMounted(true)
    }
  }

  const selectTab = (next: TabKey) => {
    if (next === tab || saving) {
      return
    }
    if (dirty[tab]) {
      if (!confirmDiscard()) {
        return
      }
      handlers.current[tab].discard?.()
    }
    showTab(next)
  }

  const onSave = useCallback(() => {
    const save = handlers.current[tab].save
    if (!canSave || save === undefined) {
      return
    }
    setSaving(true)
    void save().finally(() => setSaving(false))
  }, [canSave, tab])

  const onPrint = () => {
    if (canPrint) {
      handlers.current[tab].print?.()
    }
  }
  const onRefresh = () => handlers.current[tab].refresh?.()
  const onSearch = useCallback(() => {
    if (!saving) {
      handlers.current[tab].search?.()
    }
  }, [saving, tab])

  // ---- Anfragen anderer Masken ------------------------------------------------------------------

  useScreenRequest(request, (next) => {
    const target = jumpOf(next)
    if (target === null || saving) {
      return
    }
    if (isDirty && !confirmDiscard()) {
      return
    }
    discardAll()
    showTab(target.tab)
    // «Auftragsdetail» zeigt den Auftrag immer; «Arbeitszeiten» folgt, wenn der Sprung ihm gilt oder die
    // Etappe nennt (dann stehen beide Reiter auf demselben Auftrag).
    setJumps({ positions: target.jump, hours: target.tab === 'hours' || target.jump.taskId !== null ? target.jump : null })
  })

  // ---- Tastatur, Rahmen, Browser ---------------------------------------------------------------

  // Ctrl+S speichert, F3 sucht – nur in der sichtbaren Maske und nicht hinter einem offenen Dialog.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      const isSave = (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's'
      const isSearch = event.key === 'F3' && !event.ctrlKey && !event.altKey && !event.metaKey
      if (!isSave && !isSearch) {
        return
      }
      event.preventDefault()
      if (document.querySelector('dialog[open]') !== null) {
        return
      }
      if (isSave) {
        onSave()
      } else {
        onSearch()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, onSave, onSearch])

  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  // ---- Ausgabe ----------------------------------------------------------------------------------

  const tabProps = (key: TabKey): FeedbackTabProps => ({ ...registration[key], active: active && tab === key, readOnly, jump: jumps[key] })
  const loading = busy[tab] && !saving

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Auftragsdetail rückmelden</ScreenTitle>
        <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
          {saving ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton
          icon="print"
          onClick={onPrint}
          disabled={!canPrint || saving}
          title={canPrint ? 'Liste «Amortisation Packmaterial» drucken' : 'Gedruckt wird im Reiter «Auftragsdetail» (Liste «Amortisation Packmaterial»).'}
        >
          Drucken
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={saving || busy[tab]}>
          {loading ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        <ToolbarButton icon="search" onClick={onSearch} disabled={saving} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        {readOnly && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      <TabBar>
        <TabButton tab="positions" current={tab} onSelect={selectTab} disabled={saving}>
          Auftragsdetail
        </TabButton>
        <TabButton tab="hours" current={tab} onSelect={selectTab} disabled={saving}>
          Arbeitszeiten
        </TabButton>
      </TabBar>

      <div className={cx('min-h-0 flex-1 flex-col', tab === 'positions' ? 'flex' : 'hidden')}>
        <PositionReportTab {...tabProps('positions')} />
      </div>
      {hoursMounted && (
        <div className={cx('min-h-0 flex-1 flex-col', tab === 'hours' ? 'flex' : 'hidden')}>
          <HoursTab {...tabProps('hours')} />
        </div>
      )}
    </Screen>
  )
}
