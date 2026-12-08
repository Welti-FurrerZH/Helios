// Ziehen mit den Zeiger-Ereignissen des Browsers (Entwurf Disposition 8.4), ohne Bibliothek und ohne
// React: Die Quelle ruft `beginPointerDrag` aus ihrem `onPointerDown`; ab einer kleinen Strecke gilt
// die Bewegung als Ziehen. Escape bricht ab. Nach einem Ziehen wird der folgende Klick verschluckt,
// damit die Quelle nicht zugleich gewählt wird.

/** Was `beginPointerDrag` vom auslösenden Ereignis braucht (passt auf `React.PointerEvent`). */
export interface PointerStart {
  pointerId: number
  clientX: number
  clientY: number
  button: number
  currentTarget: Element
}

export interface PointerDragHandlers {
  /** Die Strecke ist überschritten: Das Ziehen beginnt. */
  onStart?: (event: PointerEvent) => void
  /** Bewegung seit dem Drücken in Pixeln. */
  onMove: (dx: number, dy: number, event: PointerEvent) => void
  /** Losgelassen nach einem Ziehen. */
  onEnd: (dx: number, dy: number, event: PointerEvent) => void
  /** Abgebrochen (Escape, Zeiger verloren) nach begonnenem Ziehen. */
  onCancel?: () => void
}

function suppressNextClick(): void {
  const stop = (event: MouseEvent) => {
    event.stopPropagation()
    event.preventDefault()
  }
  window.addEventListener('click', stop, { capture: true, once: true })
  window.setTimeout(() => window.removeEventListener('click', stop, { capture: true }), 0)
}

/** Ziel unter dem Zeiger: Wert des Attributs am nächsten umgebenden Element, das es trägt; sonst `null`. */
export function dropValueAt(x: number, y: number, attribute: string): string | null {
  const element = document.elementFromPoint(x, y)
  const holder = element?.closest(`[${attribute}]`) ?? null
  return holder?.getAttribute(attribute) ?? null
}

export function beginPointerDrag(start: PointerStart, handlers: PointerDragHandlers, threshold = 4): void {
  if (start.button !== 0) {
    return
  }
  const { pointerId, clientX: startX, clientY: startY, currentTarget: target } = start
  let dragging = false
  let done = false

  // Den Zeiger erst binden, wenn wirklich gezogen wird: Ein gebundener Zeiger lenkt im Browser auch
  // den folgenden Klick auf die Quelle um. Hängt die Quelle um ein anklickbares Element (Zeile im
  // Lagerbaum, Liste), käme ein einfacher Klick sonst nie bei diesem an.
  const capture = () => {
    try {
      target.setPointerCapture(pointerId)
    } catch {
      // Ohne Bindung an die Quelle laufen die Ereignisse weiter über das Fenster.
    }
  }

  const finish = () => {
    done = true
    window.removeEventListener('pointermove', onMove)
    window.removeEventListener('pointerup', onUp)
    window.removeEventListener('pointercancel', onCancel)
    window.removeEventListener('keydown', onKeyDown, true)
    if (dragging) {
      try {
        target.releasePointerCapture(pointerId)
      } catch {
        // Die Quelle ist nicht mehr eingehängt oder hält den Zeiger nicht mehr.
      }
    }
  }

  function onMove(event: PointerEvent) {
    if (done || event.pointerId !== pointerId) {
      return
    }
    const dx = event.clientX - startX
    const dy = event.clientY - startY
    if (!dragging) {
      if (Math.hypot(dx, dy) < threshold) {
        return
      }
      dragging = true
      capture()
      handlers.onStart?.(event)
    }
    handlers.onMove(dx, dy, event)
  }

  function onUp(event: PointerEvent) {
    if (done || event.pointerId !== pointerId) {
      return
    }
    finish()
    if (dragging) {
      suppressNextClick()
      handlers.onEnd(event.clientX - startX, event.clientY - startY, event)
    }
  }

  function onCancel(event: PointerEvent) {
    if (done || event.pointerId !== pointerId) {
      return
    }
    finish()
    if (dragging) {
      handlers.onCancel?.()
    }
  }

  function onKeyDown(event: KeyboardEvent) {
    if (done || event.key !== 'Escape') {
      return
    }
    finish()
    if (dragging) {
      event.preventDefault()
      event.stopPropagation()
      handlers.onCancel?.()
    }
  }

  window.addEventListener('pointermove', onMove)
  window.addEventListener('pointerup', onUp)
  window.addEventListener('pointercancel', onCancel)
  window.addEventListener('keydown', onKeyDown, true)
}
