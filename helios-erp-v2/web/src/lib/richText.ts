/**
 * Formatierte Texte (Festlegung: docs/druck/formatierte-texte.md).
 *
 * Ein formatierter Text ist ein HTML-Bruchstück aus p, br, strong, em, u, ul, ol, li ohne jedes
 * Attribut. Die Prüfung übernimmt nichts aus der Eingabe: Sie liest sie (mit dem Zerleger des
 * Browsers, in einem Dokument ohne Skripte) und schreibt das Ergebnis neu, nur mit den erlaubten
 * Marken und maskiertem Text.
 *
 * Die Klasse `Builder` ist das Gegenstück zu `RichTextBuilder.cs` auf dem Server. Beide müssen
 * dieselbe Normalform liefern, sonst erscheint ein gespeicherter Text beim Laden als «geändert».
 * Wer hier etwas ändert, ändert es auch dort.
 */

const BOLD = 1
const ITALIC = 2
const UNDERLINE = 4

/** Feste Reihenfolge der Verschachtelung: strong aussen, dann em, dann u. */
const FORMATS = [
  { flag: BOLD, open: '<strong>', close: '</strong>' },
  { flag: ITALIC, open: '<em>', close: '</em>' },
  { flag: UNDERLINE, open: '<u>', close: '</u>' },
] as const

/** Halbe Unicode-Zeichen (ohne ihre zweite Hälfte); sie liessen sich nicht speichern. */
const LONE_SURROGATES = /[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]/g
/** Steuerzeichen ausser Tabulator und Zeilenumbruch. */
// eslint-disable-next-line no-control-regex
const DROPPED = /[\u0000-\u0008\u000B\u000C\u000E-\u001F\u007F-\u009F]/g
/** Ein Zeichen mit sichtbarer Wirkung (kein Leerraum, kein geschütztes Leerzeichen, keine Trennhilfe). */
// eslint-disable-next-line no-control-regex
const VISIBLE = /[^\u{0}-\u{20}\u{A0}\u{AD}\u{1680}\u{2000}-\u{200F}\u{2028}-\u{202F}\u{205F}-\u{2064}\u{3000}\u{FEFF}]/u
const NOT_SPACE = /[^ \t\n]/

/** Ein Stück Text mit einheitlicher Auszeichnung; ohne Text ein Zeilenumbruch. */
interface Run {
  text: string | null
  flags: number
}

/** Ein Absatz (genau eine Zeile) oder eine Liste (je Eintrag eine Zeile). */
interface Block {
  list: boolean
  numbered: boolean
  lines: Run[][]
}

/** p und div sind ohne jeden Inhalt eine Leerzeile; andere Blöcke sind nur eine Absatzgrenze. */
type SourceBlock = 'paragraph' | 'other'

function encode(text: string): string {
  return text.replace(/[&<>]/g, (character) => (character === '&' ? '&amp;' : character === '<' ? '&lt;' : '&gt;'))
}

/** Die Marken, die beim Wechsel der Auszeichnung offen bleiben können. */
function keep(from: number, to: number): number {
  let kept = 0
  for (const format of FORMATS) {
    if ((from & format.flag) !== (to & format.flag)) break
    kept |= from & format.flag
  }
  return kept
}

function switchFormat(from: number, to: number): string {
  const kept = keep(from, to)
  let html = ''
  for (let index = FORMATS.length - 1; index >= 0; index--) {
    const format = FORMATS[index]
    if (format && (from & format.flag) !== 0 && (kept & format.flag) === 0) html += format.close
  }
  for (const format of FORMATS) {
    if ((to & format.flag) !== 0 && (kept & format.flag) === 0) html += format.open
  }
  return html
}

function inlineHtml(runs: Run[]): string {
  const parts: string[] = []
  let open = 0
  let nextText = -1
  for (let index = 0; index < runs.length; index++) {
    const run = runs[index]
    if (!run) continue
    if (run.text === null) {
      // Über einen Zeilenumbruch hinweg bleibt nur offen, was der folgende Text auch trägt.
      if (nextText <= index) {
        nextText = index + 1
        while (nextText < runs.length && runs[nextText]?.text === null) nextText++
      }
      const kept = keep(open, runs[nextText]?.flags ?? 0)
      parts.push(switchFormat(open, kept), '<br>')
      open = kept
      continue
    }
    if (run.flags !== open) {
      parts.push(switchFormat(open, run.flags))
      open = run.flags
    }
    parts.push(encode(run.text))
  }
  parts.push(switchFormat(open, 0))
  return parts.join('')
}

/**
 * Bereinigt die Ränder eines Absatzes mit sichtbarem Inhalt: Am Anfang entfällt Leerraum bis und
 * mit dem letzten Zeilenumbruch, am Ende alles ab dem ersten Zeilenumbruch (Zeichen oder br), dem
 * nur noch Leerraum folgt. Leerzeichen und Tabulatoren ohne Umbruch bleiben.
 */
function trimLine(line: Run[]): Run[] {
  let cutRun = -1
  let cutChar = 0
  for (let runIndex = line.length - 1; runIndex >= 0; runIndex--) {
    const text = line[runIndex]?.text ?? null
    if (text === null) {
      cutRun = runIndex
      cutChar = 0
      continue
    }
    let index = text.length - 1
    for (; index >= 0; index--) {
      const character = text.charCodeAt(index)
      if (character === 10) {
        cutRun = runIndex
        cutChar = index
      } else if (character !== 32 && character !== 9) {
        break
      }
    }
    if (index >= 0) break
  }
  if (cutRun >= 0) {
    const cut = line[cutRun]
    if (cut && cut.text !== null && cutChar > 0) {
      cut.text = cut.text.slice(0, cutChar)
      line.length = cutRun + 1
    } else {
      line.length = cutRun
    }
  }

  cutRun = -1
  cutChar = 0
  for (let runIndex = 0; runIndex < line.length; runIndex++) {
    const text = line[runIndex]?.text ?? null
    if (text === null) break
    let index = 0
    for (; index < text.length; index++) {
      const character = text.charCodeAt(index)
      if (character === 10) {
        cutRun = runIndex
        cutChar = index + 1
      } else if (character !== 32 && character !== 9) {
        break
      }
    }
    if (index < text.length) break
  }
  if (cutRun >= 0) {
    const cut = line[cutRun]
    if (cut && cut.text !== null) cut.text = cut.text.slice(cutChar)
    line.splice(0, cutRun)
  }
  return line.filter((run) => run.text !== '')
}

/** Baut den formatierten Text in seiner Normalform auf (siehe RichTextBuilder.cs). */
class Builder {
  /** Geltende Auszeichnung; wer liest, setzt sie beim Betreten und Verlassen eines Elements. */
  flags = 0

  private readonly blocks: Block[] = []
  private readonly frames: { kind: SourceBlock; produced: number }[] = []
  private list: Block | null = null
  private listDepth = 0
  private inItem = false
  private line: Run[] | null = null
  private lineVisible = false
  private lineBreaks = false
  private lineExplicit = false
  private needBreak = false
  private produced = 0
  private finished = false

  text(raw: string): void {
    let text = raw.includes('\r') ? raw.replace(/\r/g, '\n') : raw
    text = text.replace(LONE_SURROGATES, '').replace(DROPPED, '')
    if (text === '') return
    if (this.needBreak) {
      // Leerraum zwischen zwei Blöcken eines Eintrags gehört zu keinem von beiden.
      const first = text.search(NOT_SPACE)
      if (first < 0) return
      text = text.slice(first)
      this.addBreak()
      this.needBreak = false
    }
    const line = (this.line ??= [])
    const last = line[line.length - 1]
    if (last && last.text !== null && last.flags === this.flags) last.text += text
    else line.push({ text, flags: this.flags })
    if (!this.lineVisible && VISIBLE.test(text)) this.lineVisible = true
  }

  lineBreak(): void {
    if (this.needBreak) {
      this.addBreak()
      this.needBreak = false
    }
    this.addBreak()
  }

  enterBlock(kind: SourceBlock): void {
    if (this.inItem) {
      // Im Eintrag einer Liste gibt es keine Absätze: Die Grenze wird ein Zeilenumbruch.
      this.needBreak = this.lineVisible
    } else {
      this.flushLine()
      this.closeImplicitList()
    }
    this.frames.push({ kind, produced: this.produced })
  }

  leaveBlock(): void {
    const frame = this.frames.pop()
    if (!frame) return
    if (this.inItem) {
      this.needBreak = this.lineVisible
      return
    }
    this.flushLine()
    this.closeImplicitList()
    if (frame.kind === 'paragraph' && frame.produced === this.produced && this.list === null) {
      // Ein Absatz ohne jeden Inhalt ist eine Leerzeile.
      this.addParagraph([])
    }
  }

  /** Eine Liste in einer Liste wird in die äussere eingeebnet. */
  enterList(numbered: boolean): void {
    // Ein Eintrag, der nur eine weitere Liste umschliesst, ist kein leerer Eintrag.
    if (!this.lineVisible) this.lineExplicit = false
    this.flushLine()
    if (this.listDepth === 0 || this.list === null) this.list = { list: true, numbered, lines: [] }
    this.listDepth++
    this.inItem = false
  }

  leaveList(): void {
    this.flushLine()
    if (this.listDepth > 0) this.listDepth--
    this.inItem = false
    if (this.listDepth === 0) this.list = null
  }

  /**
   * Beginn eines Eintrags. Ohne umgebende Liste entsteht eine Aufzählung; `numbered` wählt für
   * diesen Fall die Art (nur beim Einfügen aus Word, wo Listen als Absätze kommen).
   */
  enterItem(numbered?: boolean): void {
    this.flushLine()
    if (this.list === null || (this.listDepth === 0 && numbered !== undefined && this.list.numbered !== numbered)) {
      this.list = { list: true, numbered: numbered ?? false, lines: [] }
    }
    this.inItem = true
    this.line = []
    this.lineExplicit = true
  }

  leaveItem(): void {
    this.flushLine()
    this.inItem = false
  }

  isEmpty(): boolean {
    this.finish()
    return this.blocks.length === 0
  }

  toHtml(): string {
    this.finish()
    const parts: string[] = []
    for (const block of this.blocks) {
      if (!block.list) {
        parts.push('<p>', inlineHtml(block.lines[0] ?? []), '</p>')
        continue
      }
      parts.push(block.numbered ? '<ol>' : '<ul>')
      for (const item of block.lines) parts.push('<li>', inlineHtml(item), '</li>')
      parts.push(block.numbered ? '</ol>' : '</ul>')
    }
    return parts.join('')
  }

  toPlain(): string {
    this.finish()
    const lines: string[] = []
    for (const block of this.blocks) {
      let number = 0
      for (const line of block.lines) {
        number++
        const prefix = !block.list ? '' : block.numbered ? `${number}. ` : '\u{2022} '
        lines.push(prefix + line.map((run) => run.text ?? '\n').join(''))
      }
    }
    return lines.join('\n')
  }

  private addBreak(): void {
    const line = (this.line ??= [])
    line.push({ text: null, flags: 0 })
    this.lineBreaks = true
  }

  private flushLine(): void {
    const line = this.line
    const visible = this.lineVisible
    const breaks = this.lineBreaks
    const explicitItem = this.lineExplicit
    this.line = null
    this.lineVisible = false
    this.lineBreaks = false
    this.lineExplicit = false
    this.needBreak = false
    if (line === null) return

    if (this.list !== null && this.listDepth === 0 && !explicitItem) {
      // Inhalt hinter einem Eintrag ohne umgebende Liste: Er beendet diese Aufzählung.
      if (!visible && !breaks) return
      this.list = null
    }
    if (this.list !== null) {
      if (visible) this.addItem(trimLine(line))
      else if (explicitItem) this.addItem([])
      return
    }
    if (visible) this.addParagraph(trimLine(line))
    else if (breaks) this.addParagraph([])
  }

  private closeImplicitList(): void {
    if (this.listDepth === 0) this.list = null
  }

  private addParagraph(runs: Run[]): void {
    this.blocks.push({ list: false, numbered: false, lines: [runs] })
    this.produced++
  }

  private addItem(runs: Run[]): void {
    if (this.list === null) return
    if (this.list.lines.length === 0) this.blocks.push(this.list)
    this.list.lines.push(runs)
    this.produced++
  }

  /** Leere Absätze und leere Einträge am Ende entfallen. */
  private finish(): void {
    if (this.finished) return
    this.finished = true
    this.flushLine()
    for (let index = this.blocks.length - 1; index >= 0; index--) {
      const lines = this.blocks[index]?.lines ?? []
      while (lines.length > 0 && lines[lines.length - 1]?.length === 0) lines.pop()
      if (lines.length > 0) break
      this.blocks.pop()
    }
  }
}

type ElementKind =
  | 'bold'
  | 'italic'
  | 'underline'
  | 'break'
  | 'paragraph'
  | 'heading'
  | 'block'
  | 'rule'
  | 'bullets'
  | 'numbers'
  | 'item'
  | 'dropped'

/**
 * Alle Elemente mit eigener Bedeutung; jedes andere entfällt, sein Inhalt bleibt. Die einzige
 * Stelle der Oberfläche, an der die erlaubten Elemente geführt sind (Server: RichTextHtmlReader.cs).
 */
const ELEMENTS = new Map<string, ElementKind>([
  ['b', 'bold'],
  ['strong', 'bold'],
  ['i', 'italic'],
  ['em', 'italic'],
  ['u', 'underline'],
  ['br', 'break'],
  ['p', 'paragraph'],
  ['div', 'paragraph'],
  ['h1', 'heading'],
  ['h2', 'heading'],
  ['h3', 'heading'],
  ['h4', 'heading'],
  ['h5', 'heading'],
  ['h6', 'heading'],
  ['hr', 'rule'],
  ['ul', 'bullets'],
  ['menu', 'bullets'],
  ['dir', 'bullets'],
  ['ol', 'numbers'],
  ['li', 'item'],
  ...[
    'blockquote', 'pre', 'listing', 'xmp', 'table', 'caption', 'thead', 'tbody', 'tfoot', 'tr', 'td', 'th', 'address',
    'article', 'aside', 'section', 'header', 'footer', 'nav', 'main', 'figure', 'figcaption', 'form', 'fieldset',
    'legend', 'dl', 'dt', 'dd', 'center', 'details', 'summary', 'hgroup', 'dialog',
  ].map((name): [string, ElementKind] => [name, 'block']),
  ...['script', 'style', 'iframe', 'title', 'head', 'object', 'svg', 'math', 'template'].map(
    (name): [string, ElementKind] => [name, 'dropped'],
  ),
])

/** Was beim Verlassen eines Elements zu tun ist, und die Auszeichnung davor. */
interface Entered {
  flags: number
  close: 'block' | 'list' | 'item' | null
}

/** Auszeichnung aus einer Stilangabe; nur beim Lesen des Eingabefeldes und beim Einfügen. */
function styleFlags(flags: number, style: string): number {
  let result = flags
  const weight = /(?:^|;)\s*font-weight\s*:\s*([a-z0-9]+)/i.exec(style)?.[1]?.toLowerCase()
  if (weight) {
    if (weight === 'bold' || weight === 'bolder' || Number(weight) >= 600) result |= BOLD
    else if (weight === 'normal' || weight === 'lighter' || Number(weight) <= 500) result &= ~BOLD
  }
  const slant = /(?:^|;)\s*font-style\s*:\s*([a-z]+)/i.exec(style)?.[1]?.toLowerCase()
  if (slant === 'italic' || slant === 'oblique') result |= ITALIC
  else if (slant === 'normal') result &= ~ITALIC
  const decoration = /(?:^|;)\s*text-decoration(?:-line)?\s*:\s*([^;]+)/i.exec(style)?.[1]?.toLowerCase()
  if (decoration) {
    if (decoration.includes('underline')) result |= UNDERLINE
    else if (decoration.includes('none')) result &= ~UNDERLINE
  }
  return result
}

/** Word schreibt Listen als Absätze mit «mso-list»; das Aufzählungszeichen steht in einem eigenen Element. */
const WORD_LIST = /mso-list\s*:\s*(?!none|ignore)/i
const WORD_LIST_MARKER = /mso-list\s*:\s*ignore/i

function wordListIsNumbered(element: Element): boolean {
  for (const candidate of Array.from(element.querySelectorAll('[style]'))) {
    if (WORD_LIST_MARKER.test(candidate.getAttribute('style') ?? '')) {
      return /^\s*(\d+|[a-z])[.)]/i.test(candidate.textContent ?? '')
    }
  }
  return false
}

function enter(element: Element, builder: Builder, styles: boolean, entered: Entered[]): boolean {
  const kind = ELEMENTS.get(element.localName.toLowerCase())
  const style = styles ? (element.getAttribute('style') ?? '') : ''
  if (kind === 'dropped' || (style !== '' && WORD_LIST_MARKER.test(style))) return false
  if (kind === 'break') {
    builder.lineBreak()
    return false
  }
  if (kind === 'rule') {
    builder.enterBlock('other')
    builder.leaveBlock()
    return false
  }

  const state: Entered = { flags: builder.flags, close: null }
  switch (kind) {
    case 'bold':
      builder.flags |= BOLD
      break
    case 'italic':
      builder.flags |= ITALIC
      break
    case 'underline':
      builder.flags |= UNDERLINE
      break
    case 'paragraph':
      if (style !== '' && WORD_LIST.test(style)) {
        builder.enterItem(wordListIsNumbered(element))
        state.close = 'item'
      } else {
        builder.enterBlock('paragraph')
        state.close = 'block'
      }
      break
    case 'heading':
      builder.enterBlock('other')
      builder.flags |= BOLD
      state.close = 'block'
      break
    case 'block':
      builder.enterBlock('other')
      state.close = 'block'
      break
    case 'bullets':
    case 'numbers':
      builder.enterList(kind === 'numbers')
      state.close = 'list'
      break
    case 'item':
      builder.enterItem()
      state.close = 'item'
      break
    default:
      break
  }
  if (style !== '') builder.flags = styleFlags(builder.flags, style)
  entered.push(state)
  return true
}

function leave(builder: Builder, entered: Entered[]): void {
  const state = entered.pop()
  if (!state) return
  builder.flags = state.flags
  if (state.close === 'block') builder.leaveBlock()
  else if (state.close === 'list') builder.leaveList()
  else if (state.close === 'item') builder.leaveItem()
}

/** Geht ohne Rekursion durch alle Knoten unter `root` und meldet sie dem Builder. */
function readNodes(root: Node, builder: Builder, styles: boolean): void {
  const entered: Entered[] = []
  let node: Node | null = root.firstChild
  while (node) {
    let isOpen = false
    if (node.nodeType === 3) builder.text(node.nodeValue ?? '')
    else if (node.nodeType === 1) isOpen = enter(node as Element, builder, styles, entered)

    if (isOpen && node.firstChild) {
      node = node.firstChild
      continue
    }
    if (isOpen) leave(builder, entered)

    let current: Node = node
    node = null
    for (;;) {
      if (current.nextSibling) {
        node = current.nextSibling
        break
      }
      const parent: Node | null = current.parentNode
      if (!parent || parent === root) break
      leave(builder, entered)
      current = parent
    }
  }
}

function parse(html: string, styles: boolean): Builder {
  const builder = new Builder()
  if (html === '') return builder
  if (typeof DOMParser === 'undefined') {
    // Ohne Browser (z. B. in einem Werkzeug) gilt die Eingabe als reiner Text; so bleibt sie harmlos.
    builder.text(html)
    return builder
  }
  // Der Vorspann stellt den Zerleger in den Rumpf: So bleibt Leerraum am Anfang erhalten.
  const parsed = new DOMParser().parseFromString(`<!DOCTYPE html><html><head></head><body>${html}`, 'text/html')
  const root = parsed.body as Node | null
  if (root) readNodes(root, builder, styles)
  return builder
}

/** Prüft und normalisiert wie `RichText.Sanitize` auf dem Server. */
export function sanitizeRichText(html: string): string {
  return html ? parse(html, false).toHtml() : ''
}

/** Reiner Text wird formatierter Text: je Zeile ein Absatz, Zeichen maskiert (wie `RichText.FromPlainText`). */
export function plainToRichText(text: string): string {
  if (!text) return ''
  const builder = new Builder()
  for (const line of text.split(/\r\n|\r|\n/)) {
    builder.enterBlock('paragraph')
    builder.text(line)
    builder.leaveBlock()
  }
  return builder.toHtml()
}

/**
 * Formatierter Text wird reiner Text: Absatz und br werden Zeilenumbruch, Einträge beginnen mit
 * «• » oder «1. » (wie `RichText.ToPlainText`).
 */
export function richTextToPlain(html: string): string {
  return html ? parse(html, false).toPlain() : ''
}

/** Wahr, wenn kein sichtbares Zeichen enthalten ist. */
export function isRichTextEmpty(html: string): boolean {
  return !html || parse(html, false).isEmpty()
}

/**
 * Liest den Inhalt eines Eingabefeldes (contenteditable) als formatierten Text in Normalform.
 * Anders als die Prüfung von Text versteht dies auch die Auszeichnung über Stilangaben, die ein
 * Browser beim Bearbeiten setzt (font-weight, font-style, text-decoration).
 */
export function readRichTextFromDom(root: Node): string {
  const builder = new Builder()
  readNodes(root, builder, true)
  return builder.toHtml()
}

/**
 * HTML aus der Zwischenablage (Word, Outlook, Browser) wird formatierter Text in Normalform.
 * Auszeichnung über Stilangaben und die Listen von Word bleiben erhalten.
 */
export function sanitizePastedHtml(html: string): string {
  if (!html) return ''
  const fragment = /<!--StartFragment-->([\s\S]*?)<!--EndFragment-->/.exec(html)?.[1]
  return parse(fragment ?? html, true).toHtml()
}

/**
 * Formatierter Text für das Eingabefeld: Ein leerer Absatz oder Eintrag braucht dort ein br,
 * sonst hat er keine Höhe und nimmt die Schreibmarke nicht auf. `richText` muss geprüft sein.
 */
export function toEditableHtml(richText: string): string {
  if (richText === '') return '<p><br></p>'
  return richText.replaceAll('<p></p>', '<p><br></p>').replaceAll('<li></li>', '<li><br></li>')
}

/**
 * Darstellung eines formatierten Textes, gemeinsam für Anzeige (`RichTextView`) und Eingabefeld
 * (`RichTextEditor`). Tailwind setzt Absatz- und Listenstile zurück; hier stehen sie wieder.
 */
export const richTextContentClass =
  'whitespace-pre-wrap break-words leading-snug ' +
  '[&_p]:m-0 [&_p]:min-h-[1.375em] ' +
  '[&_ul]:m-0 [&_ul]:list-disc [&_ul]:pl-6 [&_ol]:m-0 [&_ol]:list-decimal [&_ol]:pl-6 [&_li]:min-h-[1.375em] ' +
  '[&_strong]:font-bold [&_b]:font-bold [&_em]:italic [&_i]:italic [&_u]:underline'
