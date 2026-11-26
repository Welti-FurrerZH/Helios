import { type KeyboardEvent, type ReactNode, useEffect, useId, useRef, useState } from 'react'
import { Button, cx, Icon, Label, ScreenTitle, SegmentedControl, Select, TextInput, Toolbar, ToolbarButton, ToolbarSeparator } from '../../../components/ui'
import { isIsoDate } from '../timeline'
import type { BoardViewMode } from './useBoardSettings'

// Werkzeugleiste der Tafel. Zuerst die Aktionen des Menüs «Datei» (Speichern Ctrl+S, Drucken Ctrl+P;
// Scheduling.resolved.xml:454-460), dann die Leiste des Originals in ihrer Reihenfolge
// (`SchedulingStrip`, Scheduling.resolved.xml:666-696): «Optionen» · Datum mit «Zum Vorherigen» und
// «Zum Nächsten» · Bereich · «Disponieren» · «Manuelles disponieren». Neu neben dem Datum der Umschalter
// «Tag / Woche» (Entwurf 8.4). «Disponieren» (mit Besetzungsvorschlag) erscheint erst, wenn es den
// Vorschlag gibt (Reg. C-058: manuelles Disponieren ist der Normalfall).

export interface BoardDepartmentOption {
  id: string
  label: string
}

export interface BoardOptionItem {
  key: string
  label: string
  /** Schalter mit Häkchen (Legende, Auftragsausführung, Zeit-Informationstips). */
  checked?: boolean
  disabled?: boolean
  /** Trennlinie vor dem Eintrag. */
  separated?: boolean
  onSelect: () => void
}

export interface BoardToolbarProps {
  canSave: boolean
  saving: boolean
  onSave: () => void
  /** `null`, solange kein Bereich gewählt ist. */
  onPrint: (() => void) | null
  options: readonly BoardOptionItem[]
  date: string
  /** Schrittweite von «Zum Vorherigen» und «Zum Nächsten» in Tagen (Tag 1, Woche 7). */
  onStep: (direction: -1 | 1) => void
  onDateChange: (date: string) => void
  view: BoardViewMode
  onViewChange: (view: BoardViewMode) => void
  departments: readonly BoardDepartmentOption[]
  departmentId: string
  /** Für Nicht-Administratoren gesperrt (Regel R-09). */
  departmentLocked: boolean
  onDepartmentChange: (departmentId: string) => void
  /** «Disponieren» anzeigen (Besetzungsvorschlag vorhanden). */
  showProposal: boolean
  onProposal: () => void
  onManual: () => void
  loading: boolean
  busy: boolean
  children?: ReactNode
}

const itemClass =
  'flex w-full items-center gap-2 rounded-control px-2.5 py-1.5 text-left text-sm text-ink hover:bg-surface-hover focus-visible:bg-brand-50 focus-visible:outline-none disabled:cursor-not-allowed disabled:bg-transparent disabled:text-ink-disabled'

/** Menü «Optionen»: schwebende Fläche unter der Schaltfläche; Pfeile, Pos1/Ende, Escape und Tab wie im Hauptmenü. */
function OptionsMenu({ items, disabled }: { items: readonly BoardOptionItem[]; disabled: boolean }) {
  const [open, setOpen] = useState(false)
  const rootRef = useRef<HTMLDivElement | null>(null)
  const menuId = useId()

  useEffect(() => {
    if (!open) {
      return undefined
    }
    const onPointerDown = (event: PointerEvent) => {
      if (rootRef.current !== null && event.target instanceof Node && !rootRef.current.contains(event.target)) {
        setOpen(false)
      }
    }
    document.addEventListener('pointerdown', onPointerDown, true)
    // Beim Öffnen steht der Fokus auf dem ersten wählbaren Eintrag.
    rootRef.current?.querySelector<HTMLButtonElement>('[role^="menuitem"]:not(:disabled)')?.focus()
    return () => document.removeEventListener('pointerdown', onPointerDown, true)
  }, [open])

  const close = (returnFocus: boolean) => {
    setOpen(false)
    if (returnFocus) {
      rootRef.current?.querySelector<HTMLButtonElement>(':scope > button')?.focus()
    }
  }

  const onMenuKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const entries = Array.from(event.currentTarget.querySelectorAll<HTMLButtonElement>('[role^="menuitem"]:not(:disabled)'))
    const index = entries.findIndex((entry) => entry === document.activeElement)
    let target: HTMLButtonElement | undefined
    if (event.key === 'ArrowDown') {
      target = entries[(index + 1) % entries.length]
    } else if (event.key === 'ArrowUp') {
      target = entries[index <= 0 ? entries.length - 1 : index - 1]
    } else if (event.key === 'Home') {
      target = entries[0]
    } else if (event.key === 'End') {
      target = entries[entries.length - 1]
    } else if (event.key === 'Escape') {
      event.stopPropagation()
      close(true)
    } else if (event.key === 'Tab') {
      close(false)
      return
    } else {
      return
    }
    event.preventDefault()
    target?.focus()
  }

  return (
    <div ref={rootRef} className="relative">
      <ToolbarButton
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        disabled={disabled}
        onClick={() => setOpen((current) => !current)}
        onKeyDown={(event) => {
          if (event.key === 'ArrowDown' && !open) {
            event.preventDefault()
            setOpen(true)
          }
        }}
      >
        Optionen
        <Icon name="chevronDown" size={14} />
      </ToolbarButton>
      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label="Optionen"
          onKeyDown={onMenuKeyDown}
          className="absolute left-0 top-full z-40 mt-1 w-72 rounded-card border border-line bg-surface-raised p-1 shadow-overlay"
        >
          {items.map((item) => (
            <div key={item.key} role="none" className={cx(item.separated === true && 'mt-1 border-t border-line pt-1')}>
              <button
                type="button"
                role={item.checked === undefined ? 'menuitem' : 'menuitemcheckbox'}
                aria-checked={item.checked}
                disabled={item.disabled}
                className={itemClass}
                onClick={() => {
                  item.onSelect()
                  // Schalter lassen das Menü offen, Aktionen schliessen es.
                  if (item.checked === undefined) {
                    close(true)
                  }
                }}
              >
                <span className="flex w-4 shrink-0 justify-center">{item.checked === true && <Icon name="check" size={14} />}</span>
                <span className="truncate">{item.label}</span>
              </button>
            </div>
          ))}
        </div>
      )}
    </div>
  )
}

export function BoardToolbar({
  canSave,
  saving,
  onSave,
  onPrint,
  options,
  date,
  onStep,
  onDateChange,
  view,
  onViewChange,
  departments,
  departmentId,
  departmentLocked,
  onDepartmentChange,
  showProposal,
  onProposal,
  onManual,
  loading,
  busy,
  children,
}: BoardToolbarProps) {
  const baseId = useId()
  return (
    <Toolbar>
      <ScreenTitle>Disposition</ScreenTitle>
      <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
        {saving ? 'Speichert …' : 'Speichern'}
      </ToolbarButton>
      <ToolbarButton icon="print" onClick={() => onPrint?.()} disabled={onPrint === null || busy} title="Drucken (Ctrl+P)">
        Drucken
      </ToolbarButton>
      <ToolbarSeparator />
      <div className="flex flex-wrap items-center gap-x-1.5 gap-y-1">
        <OptionsMenu items={options} disabled={false} />
        <div className="flex items-center gap-1">
          <Button variant="ghost" icon="chevronLeft" title="Zum Vorherigen" aria-label={view === 'week' ? 'Zur vorherigen Woche' : 'Zum vorherigen Tag'} disabled={busy} onClick={() => onStep(-1)} />
          <Label htmlFor={`${baseId}-date`} srOnly>
            Datum
          </Label>
          <TextInput
            id={`${baseId}-date`}
            type="date"
            className="w-[8.5rem] tabular-nums"
            disabled={busy}
            value={date}
            onChange={(event) => {
              if (isIsoDate(event.target.value)) {
                onDateChange(event.target.value)
              }
            }}
          />
          <Button variant="ghost" icon="chevronRight" title="Zum Nächsten" aria-label={view === 'week' ? 'Zur nächsten Woche' : 'Zum nächsten Tag'} disabled={busy} onClick={() => onStep(1)} />
        </div>
        <SegmentedControl
          aria-label="Ansicht"
          value={view}
          onChange={onViewChange}
          disabled={busy}
          items={[
            { value: 'day', label: 'Tag' },
            { value: 'week', label: 'Woche' },
          ]}
        />
        <div className="flex items-center gap-1.5">
          <Label htmlFor={`${baseId}-department`}>Bereich</Label>
          <Select
            id={`${baseId}-department`}
            className="w-44"
            disabled={departmentLocked || busy}
            title={departmentLocked ? 'Der Bereich lässt sich nur von Administratoren wechseln.' : undefined}
            value={departmentId}
            onChange={(event) => onDepartmentChange(event.target.value)}
          >
            {departmentId === '' && <option value="">(kein Bereich)</option>}
            {departments.map((department) => (
              <option key={department.id} value={department.id}>
                {department.label}
              </option>
            ))}
          </Select>
        </div>
        {showProposal && (
          <ToolbarButton onClick={onProposal} disabled={busy || loading || departmentId === ''} title="Tag laden mit Besetzungsvorschlag">
            Disponieren
          </ToolbarButton>
        )}
        <ToolbarButton icon="refresh" onClick={onManual} disabled={busy || loading || departmentId === ''} title="Ist-Stand laden, ohne Vorschlag">
          {loading ? 'Lädt …' : 'Manuelles disponieren'}
        </ToolbarButton>
      </div>
      {children}
    </Toolbar>
  )
}
