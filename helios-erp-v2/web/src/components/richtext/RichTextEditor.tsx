import {
  type ClipboardEvent,
  type DragEvent,
  type KeyboardEvent,
  type ReactNode,
  forwardRef,
  useCallback,
  useEffect,
  useImperativeHandle,
  useLayoutEffect,
  useRef,
  useState,
} from 'react'
import {
  isRichTextEmpty,
  plainToRichText,
  readRichTextFromDom,
  richTextContentClass,
  sanitizePastedHtml,
  sanitizeRichText,
  toEditableHtml,
} from '../../lib/richText'
import { cx, Icon } from '../ui'

export interface RichTextEditorHandle {
  /** Fügt reinen Text an der Schreibmarke ein (z. B. einen Platzhalter). */
  insertText(text: string): void
  focus(): void
}

export interface RichTextEditorProps {
  /** Formatierter Text. */
  value: string
  /** Liefert geprüften formatierten Text; ein Feld ohne sichtbaren Inhalt liefert "". */
  onChange: (value: string) => void
  ariaLabel: string
  /** Nur lesen: keine Werkzeugleiste, kein Eingeben. */
  disabled?: boolean
  placeholder?: string
  /** Vorgabe 160. */
  minHeightPx?: number
  /** Roter Rahmen. */
  invalid?: boolean
  id?: string
}

type Command = 'bold' | 'italic' | 'underline' | 'insertUnorderedList' | 'insertOrderedList' | 'removeFormat'

interface ToolbarState {
  bold: boolean
  italic: boolean
  underline: boolean
  bullets: boolean
  numbers: boolean
}

const noFormat: ToolbarState = { bold: false, italic: false, underline: false, bullets: false, numbers: false }

function commandState(command: string): boolean {
  try {
    return document.queryCommandState(command)
  } catch {
    return false
  }
}

function readToolbarState(): ToolbarState {
  return {
    bold: commandState('bold'),
    italic: commandState('italic'),
    underline: commandState('underline'),
    bullets: commandState('insertUnorderedList'),
    numbers: commandState('insertOrderedList'),
  }
}

function sameState(left: ToolbarState, right: ToolbarState): boolean {
  return (
    left.bold === right.bold &&
    left.italic === right.italic &&
    left.underline === right.underline &&
    left.bullets === right.bullets &&
    left.numbers === right.numbers
  )
}

/** Setzt die Schreibmarke an das Ende des Feldes. */
function caretToEnd(editor: HTMLElement): void {
  const selection = document.getSelection()
  if (!selection) return
  const range = document.createRange()
  range.selectNodeContents(editor)
  range.collapse(false)
  selection.removeAllRanges()
  selection.addRange(range)
}

/**
 * Eingabefeld für formatierten Text (fett, kursiv, unterstrichen, Aufzählung, Nummerierung).
 *
 * Das Feld ist kontrolliert, schreibt seinen Inhalt aber nur neu, wenn sich `value` von aussen
 * ändert (anderer Datensatz, Verwerfen); nach einer eigenen Eingabe bleibt der Inhalt stehen,
 * damit die Schreibmarke nicht verloren geht. Was das Feld meldet und was es anzeigt, läuft immer
 * durch die Prüfung aus `lib/richText`.
 */
export const RichTextEditor = forwardRef<RichTextEditorHandle, RichTextEditorProps>(function RichTextEditor(props, ref) {
  const { value, onChange, ariaLabel, disabled = false, placeholder, minHeightPx = 160, invalid = false, id } = props
  const editorRef = useRef<HTMLDivElement | null>(null)
  // Der Wert, dem der Inhalt des Feldes entspricht: zuletzt von aussen gesetzt oder zuletzt gemeldet.
  const shownValueRef = useRef<string | null>(null)
  const onChangeRef = useRef(onChange)
  const savedRangeRef = useRef<Range | null>(null)
  const [active, setActive] = useState<ToolbarState>(noFormat)
  const [empty, setEmpty] = useState(() => isRichTextEmpty(value))

  useEffect(() => {
    onChangeRef.current = onChange
  }, [onChange])

  // Inhalt nur neu schreiben, wenn der Wert von aussen wirklich ein anderer ist.
  useLayoutEffect(() => {
    const editor = editorRef.current
    if (!editor || shownValueRef.current === value) return
    const clean = sanitizeRichText(value)
    editor.innerHTML = toEditableHtml(clean)
    shownValueRef.current = value
    savedRangeRef.current = null
    setEmpty(clean === '')
  }, [value])

  const emit = useCallback(() => {
    const editor = editorRef.current
    if (!editor) return
    const next = readRichTextFromDom(editor)
    setEmpty(next === '')
    if (next !== shownValueRef.current) {
      shownValueRef.current = next
      onChangeRef.current(next)
    }
  }, [])

  const refreshToolbar = useCallback(() => {
    const next = readToolbarState()
    setActive((previous) => (sameState(previous, next) ? previous : next))
  }, [])

  /** Stellt die Auswahl im Feld wieder her, wenn der Fokus inzwischen woanders war. */
  const restoreSelection = useCallback((editor: HTMLElement) => {
    const selection = document.getSelection()
    if (!selection) return
    if (selection.rangeCount > 0 && editor.contains(selection.getRangeAt(0).commonAncestorContainer)) return
    const saved = savedRangeRef.current
    if (saved && editor.contains(saved.startContainer) && editor.contains(saved.endContainer)) {
      selection.removeAllRanges()
      selection.addRange(saved)
    } else {
      caretToEnd(editor)
    }
  }, [])

  const insertHtml = useCallback(
    (richText: string) => {
      if (richText === '') return
      // Ein einzelner Absatz wird als Text in den laufenden Absatz gesetzt, nicht als neuer Absatz.
      const single = richText.startsWith('<p>') && richText.indexOf('</p>') === richText.length - 4
      const html = single ? richText.slice(3, -4) : toEditableHtml(richText)
      document.execCommand('insertHTML', false, html)
      emit()
    },
    [emit],
  )

  const insertPlain = useCallback(
    (text: string) => {
      if (text === '') return
      if (/[\r\n]/.test(text)) {
        insertHtml(plainToRichText(text))
        return
      }
      if (!document.execCommand('insertText', false, text)) {
        const selection = document.getSelection()
        if (selection && selection.rangeCount > 0) {
          const range = selection.getRangeAt(0)
          range.deleteContents()
          range.insertNode(document.createTextNode(text))
          range.collapse(false)
        }
      }
      emit()
    },
    [emit, insertHtml],
  )

  const run = useCallback(
    (command: Command) => {
      const editor = editorRef.current
      if (!editor || disabled) return
      editor.focus()
      restoreSelection(editor)
      document.execCommand(command, false)
      emit()
      refreshToolbar()
    },
    [disabled, emit, refreshToolbar, restoreSelection],
  )

  useImperativeHandle(
    ref,
    () => ({
      insertText(text: string) {
        const editor = editorRef.current
        if (!editor || disabled) return
        editor.focus()
        restoreSelection(editor)
        insertPlain(text)
      },
      focus() {
        editorRef.current?.focus()
      },
    }),
    [disabled, insertPlain, restoreSelection],
  )

  // Auswahl merken (für Werkzeugleiste und insertText) und den Zustand der Schaltflächen nachführen.
  useEffect(() => {
    if (disabled) return
    const onSelectionChange = () => {
      const editor = editorRef.current
      const selection = document.getSelection()
      if (!editor || !selection || selection.rangeCount === 0) return
      const range = selection.getRangeAt(0)
      if (!editor.contains(range.commonAncestorContainer)) return
      savedRangeRef.current = range.cloneRange()
      refreshToolbar()
    }
    document.addEventListener('selectionchange', onSelectionChange)
    return () => document.removeEventListener('selectionchange', onSelectionChange)
  }, [disabled, refreshToolbar])

  const handleFocus = () => {
    // Absätze als p, Auszeichnung als Elemente (b, i, u) statt als Stilangaben.
    try {
      document.execCommand('defaultParagraphSeparator', false, 'p')
      document.execCommand('styleWithCSS', false, 'false')
    } catch {
      // Ein Browser, der die Einstellung nicht kennt: Die Prüfung gleicht es beim Lesen aus.
    }
  }

  const handleInput = () => {
    const editor = editorRef.current
    if (!editor) return
    if (editor.childNodes.length === 0) {
      // Ganz geleert: wieder ein leerer Absatz, damit weiter in Absätzen geschrieben wird.
      editor.innerHTML = toEditableHtml('')
      caretToEnd(editor)
    }
    emit()
  }

  const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey) return
    const key = event.key.toLowerCase()
    const command: Command | null = key === 'b' ? 'bold' : key === 'i' ? 'italic' : key === 'u' ? 'underline' : null
    if (!command) return
    event.preventDefault()
    run(command)
  }

  /** Fremder Inhalt (Zwischenablage, Ziehen) kommt nie ungeprüft in das Feld. */
  const insertForeign = (data: DataTransfer | null) => {
    if (!data) return
    const html = data.getData('text/html')
    const clean = html ? sanitizePastedHtml(html) : ''
    if (clean !== '') insertHtml(clean)
    else insertPlain(data.getData('text/plain'))
  }

  const handlePaste = (event: ClipboardEvent<HTMLDivElement>) => {
    event.preventDefault()
    if (!disabled) insertForeign(event.clipboardData)
  }

  const handleDrop = (event: DragEvent<HTMLDivElement>) => {
    event.preventDefault()
    const editor = editorRef.current
    if (!editor || disabled) return
    editor.focus()
    const selection = document.getSelection()
    const range =
      typeof document.caretRangeFromPoint === 'function' ? document.caretRangeFromPoint(event.clientX, event.clientY) : null
    if (selection && range && editor.contains(range.startContainer)) {
      selection.removeAllRanges()
      selection.addRange(range)
    } else {
      restoreSelection(editor)
    }
    insertForeign(event.dataTransfer)
  }

  // Rahmen wie bei den Eingabebausteinen (`components/ui`): Rand `line-control`, im Fokus Rand und
  // Ring in der Markenfarbe, fehlerhaft rot. Nur lesen: zurückgenommene Fläche und kräftige Linie –
  // nichts wird durchscheinend, der Text bleibt gut lesbar.
  const frameTone = invalid
    ? 'border-danger focus-within:ring-2 focus-within:ring-danger/25'
    : disabled
      ? 'border-line-strong'
      : 'border-line-control focus-within:border-focus focus-within:ring-2 focus-within:ring-focus/25 [&:not(:focus-within):hover]:border-ink-subtle'
  const frameState = disabled ? 'bg-surface-muted text-ink-muted' : 'bg-surface text-ink shadow-xs'

  return (
    <div className={cx('w-full rounded-control border text-sm transition-[border-color,box-shadow]', frameTone, frameState)}>
      {!disabled && (
        <div
          role="toolbar"
          aria-label={`Formatierung: ${ariaLabel}`}
          className="flex flex-wrap items-center gap-0.5 border-b border-line px-1 py-1"
        >
          {/* Nur Sinnbilder: Name (aria-label) und Hinweis unter dem Mauszeiger (title) gibt `title`. */}
          <ToolButton title="Fett (Ctrl+B)" pressed={active.bold} onRun={() => run('bold')}>
            <Icon name="bold" />
          </ToolButton>
          <ToolButton title="Kursiv (Ctrl+I)" pressed={active.italic} onRun={() => run('italic')}>
            <Icon name="italic" />
          </ToolButton>
          <ToolButton title="Unterstrichen (Ctrl+U)" pressed={active.underline} onRun={() => run('underline')}>
            <Icon name="underline" />
          </ToolButton>
          <span aria-hidden="true" className="mx-1 h-4 w-px shrink-0 bg-line-strong" />
          <ToolButton title="Aufzählung" pressed={active.bullets} onRun={() => run('insertUnorderedList')}>
            <Icon name="bulletList" />
          </ToolButton>
          <ToolButton title="Nummerierung" pressed={active.numbers} onRun={() => run('insertOrderedList')}>
            <Icon name="numberedList" />
          </ToolButton>
          <span aria-hidden="true" className="mx-1 h-4 w-px shrink-0 bg-line-strong" />
          <ToolButton title="Formatierung entfernen" onRun={() => run('removeFormat')}>
            <Icon name="clearFormat" />
          </ToolButton>
        </div>
      )}
      <div className="relative">
        <div
          ref={editorRef}
          id={id}
          role="textbox"
          aria-multiline="true"
          aria-label={ariaLabel}
          aria-disabled={disabled}
          aria-readonly={disabled}
          aria-invalid={invalid || undefined}
          aria-placeholder={placeholder}
          contentEditable={!disabled}
          suppressContentEditableWarning
          spellCheck
          tabIndex={disabled ? undefined : 0}
          className={`${richTextContentClass} resize-y overflow-auto px-2.5 py-1.5 outline-none`}
          style={{ minHeight: minHeightPx }}
          onFocus={handleFocus}
          onInput={handleInput}
          onKeyDown={handleKeyDown}
          onPaste={handlePaste}
          onDrop={handleDrop}
        />
        {empty && placeholder && !disabled && (
          <div aria-hidden="true" className="pointer-events-none absolute left-2.5 top-1.5 text-ink-subtle">
            {placeholder}
          </div>
        )}
      </div>
    </div>
  )
})

/**
 * Schaltfläche der Werkzeugleiste: zart wie die Schaltflächen der Masken, gedrückt mit der zarten
 * Markenfläche und der Akzentlinie der Auswahl.
 */
function ToolButton(props: { title: string; pressed?: boolean; onRun: () => void; children: ReactNode }) {
  const tone = props.pressed
    ? 'border-brand-600 bg-brand-50 text-brand-900'
    : 'border-transparent text-ink-muted hover:bg-surface-hover hover:text-ink active:bg-line'
  return (
    <button
      type="button"
      title={props.title}
      aria-label={props.title}
      aria-pressed={props.pressed}
      // Die Auswahl im Feld bleibt beim Klicken stehen.
      onMouseDown={(event) => event.preventDefault()}
      onClick={props.onRun}
      className={cx(
        'inline-flex size-7 shrink-0 items-center justify-center rounded-control border transition-colors focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-focus disabled:cursor-not-allowed disabled:text-ink-disabled',
        tone,
      )}
    >
      {props.children}
    </button>
  )
}
