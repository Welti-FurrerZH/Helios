import { type KeyboardEvent, useCallback, useEffect, useRef, useState } from 'react'
import { cx } from '../../../../../components/ui'
import { CameraDialog, isCameraAvailable } from './CameraDialog'
import { isCharacterKey, isScanTerminator } from './scanGuard'
import { newId } from './scannerLogic'
import { IconButton, touchInputClass } from './ui'

// Scanfeld (Entwurf «Scanner-App» 8.5, WR-S10, WR-S23): immer fokussiert, `inputmode="none"` (keine
// Bildschirmtastatur), Abschluss mit Enter oder Tab; jeder Scan erhält eine `scanId`. Symbol «Tastatur» für die
// Eingabe von Hand, Symbol «Kamera» (nur, wenn vorhanden). Tippt der Scanner, während der Fokus auf einem Knopf
// liegt, landen die Zeichen trotzdem hier.

export interface ScanEvent {
  /** Kennung des Scans; dieselbe bei Wiederholung und Rückfragen (WR-S23). */
  scanId: string
  text: string
  /** Symbologie, wenn bekannt (Kamera); sonst entscheidet der Server (AIM-Kennung oder Muster, WR-S11). */
  symbology: string | null
}

export interface ScanFieldProps {
  onScan: (scan: ScanEvent) => void
  /** Nur Ansicht (Auftrag ohne Annahme, 5.3 Schritt 3): Feld grau; ein Scan geht an `onRejected`. */
  disabled?: boolean
  onRejected?: (text: string) => void
  placeholder?: string
  /** Hinweis im gesperrten Feld («Nur Ansicht», beim Laden «Wird geladen …»). */
  disabledText?: string
}

const isEditable = (target: EventTarget | null): boolean =>
  target instanceof HTMLElement && (target.isContentEditable || target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement || target instanceof HTMLSelectElement)

const dialogOpen = (): boolean => document.querySelector('dialog[open]') !== null

/** Der Scanner hat Vorrang, solange nichts anderes den Fokus braucht. */
const freeForScanner = (): boolean => !dialogOpen() && (document.activeElement === null || document.activeElement === document.body)

export function ScanField({ onScan, disabled = false, onRejected, placeholder = 'Scannen', disabledText = 'Nur Ansicht' }: ScanFieldProps) {
  const input = useRef<HTMLInputElement>(null)
  const [text, setText] = useState('')
  const buffer = useRef('')
  const [manual, setManual] = useState(false)
  const manualRef = useRef(false)
  const [camera, setCamera] = useState(false)
  const cameraAvailable = useRef(isCameraAvailable())
  const handlers = useRef({ onScan, onRejected })

  useEffect(() => {
    handlers.current = { onScan, onRejected }
  }, [onScan, onRejected])

  const finish = useCallback(
    (value: string) => {
      setText('')
      buffer.current = ''
      if (manualRef.current) {
        manualRef.current = false
        setManual(false)
        // Bildschirmtastatur schliessen: Fokus kurz abgeben und mit `inputmode="none"` zurückholen.
        window.setTimeout(() => {
          input.current?.blur()
          input.current?.focus({ preventScroll: true })
        }, 0)
      }
      if (value.trim() === '') {
        return
      }
      if (disabled) {
        handlers.current.onRejected?.(value)
        return
      }
      handlers.current.onScan({ scanId: newId(), text: value, symbology: null })
    },
    [disabled],
  )

  // Fokus halten: nach Dialogen, Menü und Tippen auf die Liste kehrt er hierher zurück.
  useEffect(() => {
    if (disabled || manual) {
      return undefined
    }
    input.current?.focus({ preventScroll: true })
    const timer = window.setInterval(() => {
      if (freeForScanner()) {
        input.current?.focus({ preventScroll: true })
      }
    }, 400)
    return () => window.clearInterval(timer)
  }, [disabled, manual])

  // Zeichen, die ankommen, während ein Knopf den Fokus hat (oder das Feld gesperrt ist), gehören dem Scan.
  useEffect(() => {
    const onKeyDown = (event: globalThis.KeyboardEvent) => {
      if (event.defaultPrevented || dialogOpen()) {
        return
      }
      const field = input.current
      if (!field || event.target === field || isEditable(event.target)) {
        return
      }
      if (isCharacterKey(event)) {
        event.preventDefault()
        buffer.current += event.key
        if (disabled) {
          return
        }
        setText(buffer.current)
        field.focus({ preventScroll: true })
      } else if (isScanTerminator(event.key) && buffer.current !== '') {
        event.preventDefault()
        finish(buffer.current)
      }
    }
    window.addEventListener('keydown', onKeyDown, true)
    return () => window.removeEventListener('keydown', onKeyDown, true)
  }, [disabled, finish])

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (isScanTerminator(event.key)) {
      event.preventDefault()
      finish(event.currentTarget.value)
    }
  }

  const toggleManual = () => {
    manualRef.current = !manualRef.current
    setManual(manualRef.current)
    // Die Bildschirmtastatur erscheint erst, wenn das Feld mit `inputmode="text"` neu den Fokus erhält.
    window.setTimeout(() => {
      input.current?.blur()
      input.current?.focus()
    }, 0)
  }

  return (
    <div className="flex shrink-0 items-center gap-1 border-b border-line bg-surface px-2 py-2">
      <input
        ref={input}
        type="text"
        inputMode={manual ? 'text' : 'none'}
        enterKeyHint="done"
        autoComplete="off"
        autoCorrect="off"
        autoCapitalize="off"
        spellCheck={false}
        aria-label="Scanfeld"
        placeholder={disabled ? disabledText : manual ? 'Code eingeben' : placeholder}
        disabled={disabled}
        maxLength={400}
        className={cx(touchInputClass, 'min-w-0 flex-1')}
        value={text}
        onChange={(event) => {
          setText(event.target.value)
          buffer.current = event.target.value
        }}
        onKeyDown={onKeyDown}
      />
      <IconButton icon="keyboard" iconSize={22} label="Tastatur" pressed={manual} disabled={disabled} onClick={toggleManual} />
      {cameraAvailable.current && <IconButton icon="camera" iconSize={22} label="Kamera" disabled={disabled} onClick={() => setCamera(true)} />}
      {camera && (
        <CameraDialog
          onClose={() => setCamera(false)}
          onDetected={(value, symbology) => {
            setCamera(false)
            handlers.current.onScan({ scanId: newId(), text: value, symbology })
          }}
        />
      )}
    </div>
  )
}
