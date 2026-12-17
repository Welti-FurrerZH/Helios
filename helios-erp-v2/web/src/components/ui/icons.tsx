import type { SVGAttributes } from 'react'
import { cx } from './cx'

// Sinnbilder von Helios: eigene Zeichnungen als Inline-SVG, alle im selben Strich
// (Raster 24 × 24, Strichstärke 1.75, runde Enden, keine Füllung). Sie übernehmen die
// Schriftfarbe ihrer Umgebung (`currentColor`). Nichts wird aus dem Netz geladen.
//
// Ein neues Sinnbild kommt hier dazu – als Liste von Pfaden im selben Raster –, nie als
// eigenes SVG in einer Maske.

const circle = 'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z'

const paths = {
  /** Neu, Hinzufügen. */
  plus: ['M12 5v14', 'M5 12h14'],
  /** Speichern. */
  save: ['M5 3h11l4 4v13a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z', 'M8 3v5h7V3', 'M8 21v-6h8v6'],
  /** Löschen, Entfernen. */
  trash: ['M4 7h16', 'M9 7V4h6v3', 'M6 7l1 13h10l1-13', 'M10 11v5', 'M14 11v5'],
  /** Aktualisieren, Erneut laden. */
  refresh: ['M4 12a8 8 0 0 1 13.66-5.66L20 8.5', 'M20 4v4.5h-4.5', 'M20 12a8 8 0 0 1-13.66 5.66L4 15.5', 'M4 20v-4.5h4.5'],
  /** Suchen. */
  search: ['M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14z', 'M16.2 16.2l4.3 4.3'],
  /** Schliessen. */
  close: ['M6 6l12 12', 'M18 6L6 18'],
  chevronDown: ['M6 9l6 6 6-6'],
  chevronUp: ['M6 15l6-6 6 6'],
  chevronLeft: ['M15 6l-6 6 6 6'],
  chevronRight: ['M9 6l6 6-6 6'],
  arrowLeft: ['M19 12H5', 'M11 6l-6 6 6 6'],
  arrowRight: ['M5 12h14', 'M13 6l6 6-6 6'],
  arrowUp: ['M12 19V5', 'M6 11l6-6 6 6'],
  arrowDown: ['M12 5v14', 'M6 13l6 6 6-6'],
  /** Warnung. */
  warning: ['M12 3.5L2.5 20h19L12 3.5z', 'M12 10v4.5', 'M12 17.25v.25'],
  /** Hinweis. */
  info: [circle, 'M12 11v5.5', 'M12 7.5v.25'],
  /** Fehler. */
  error: [circle, 'M12 7.5v5.5', 'M12 16.25v.25'],
  /** Häkchen. */
  check: ['M5 12.5l4.5 4.5L19 7.5'],
  /** Erfolg. */
  success: [circle, 'M8 12.5l2.75 2.75L16 9.5'],
  /** Benutzer. */
  user: ['M12 4a4 4 0 1 0 0 8 4 4 0 0 0 0-8z', 'M4.5 20.5a7.5 7.5 0 0 1 15 0'],
  /** Schloss: gesperrt, nur lesen. */
  lock: ['M6 11h12a1 1 0 0 1 1 1v8a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1v-8a1 1 0 0 1 1-1z', 'M8 11V7.5a4 4 0 0 1 8 0V11'],
  /** Schlüssel: Passwort. */
  key: ['M8 12a4 4 0 1 0 0 8 4 4 0 0 0 0-8z', 'M10.9 13.1L20 4', 'M17 7l2.5 2.5', 'M14 10l2 2'],
  /** Drucken. */
  print: ['M7 8V3h10v5', 'M7 17H5a1 1 0 0 1-1-1V9a1 1 0 0 1 1-1h14a1 1 0 0 1 1 1v7a1 1 0 0 1-1 1h-2', 'M7 14h10v7H7z'],
  /** Vorschau, Anzeigen. */
  preview: ['M2.5 12c2.2-4.2 5.4-6.5 9.5-6.5s7.3 2.3 9.5 6.5c-2.2 4.2-5.4 6.5-9.5 6.5S4.7 16.2 2.5 12z', 'M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6z'],
  /** Bearbeiten. */
  edit: ['M4 20l1-4.5L16.5 4a2.12 2.12 0 0 1 3 3L8.5 19 4 20z', 'M14.5 6l3 3'],
  /** Kopieren. */
  copy: ['M9 9h10a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H9a1 1 0 0 1-1-1V10a1 1 0 0 1 1-1z', 'M5 15H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v1'],
  /** Filter. */
  filter: ['M4 5h16l-6.5 7.5V19l-3 1.5v-8L4 5z'],
  /** Datum, Kalender. */
  calendar: ['M5 5h14a1 1 0 0 1 1 1v13a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1z', 'M4 10h16', 'M8 3v4', 'M16 3v4'],
  /** Abmelden. */
  signOut: ['M10 4H6a1 1 0 0 0-1 1v14a1 1 0 0 0 1 1h4', 'M15 8l4 4-4 4', 'M19 12H9'],
  /** Firma. */
  building: ['M5 21V5a1 1 0 0 1 1-1h7a1 1 0 0 1 1 1v16', 'M14 10h4a1 1 0 0 1 1 1v10', 'M3 21h18', 'M8 8h3', 'M8 12h3', 'M8 16h3'],
  /** Herunterladen, Exportieren. */
  download: ['M12 4v11', 'M7.5 10.5L12 15l4.5-4.5', 'M5 20h14'],
  /** Hochladen, Importieren. */
  upload: ['M12 15V4', 'M7.5 8.5L12 4l4.5 4.5', 'M5 20h14'],
  /** Verwerfen, Zurücksetzen. */
  undo: ['M8 5L4 9l4 4', 'M4 9h10.5a5.5 5.5 0 0 1 0 11H9'],
  /** Dokument, Vorlage. */
  document: ['M7 3h7l5 5v12a1 1 0 0 1-1 1H7a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z', 'M14 3v5h5'],
  /** E-Mail. */
  mail: ['M4 6h16a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1z', 'M3.5 7.5l8.5 6 8.5-6'],

  // Formatierung im Texteditor (`components/richtext/RichTextEditor`)
  /** Fett. */
  bold: ['M7 4.5h6a3.75 3.75 0 0 1 0 7.5H7z', 'M7 12h7a3.75 3.75 0 0 1 0 7.5H7z'],
  /** Kursiv. */
  italic: ['M10 4.5h8', 'M6 19.5h8', 'M14.5 4.5l-5 15'],
  /** Unterstrichen. */
  underline: ['M7 4v6.5a5 5 0 0 0 10 0V4', 'M5 20h14'],
  /** Aufzählung. */
  bulletList: ['M9 6.5h11', 'M9 12h11', 'M9 17.5h11', 'M4.5 6.5h.01', 'M4.5 12h.01', 'M4.5 17.5h.01'],
  /** Nummerierung. */
  numberedList: ['M10 6.5h10', 'M10 12h10', 'M10 17.5h10', 'M4 5l1.5-1v5', 'M3.75 9h3.5', 'M3.75 14.5a1.6 1.6 0 0 1 3 .6c0 1.1-3 2.2-3 3.9h3.25'],
  /** Formatierung entfernen. */
  clearFormat: ['M5 7V4.5h14V7', 'M12 4.5l-3.5 15', 'M6 19.5h5', 'M15 14.5l5 5', 'M20 14.5l-5 5'],

  // Scanner-App des WMS (`features/warehouse/wms/scanner/app`)
  /** Menü. */
  menu: ['M4 7h16', 'M4 12h16', 'M4 17h16'],
  /** Tastatur: Code von Hand eingeben. */
  keyboard: [
    'M4 6h16a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1z',
    'M7 10h.01',
    'M10.5 10h.01',
    'M14 10h.01',
    'M17 10h.01',
    'M8 14h8',
  ],
  /** Kamera: Code mit der Kamera lesen. */
  camera: [
    'M5 7.5h2.5L9 5h6l1.5 2.5H19a1 1 0 0 1 1 1V18a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V8.5a1 1 0 0 1 1-1z',
    'M12 10a3.25 3.25 0 1 0 0 6.5 3.25 3.25 0 0 0 0-6.5z',
  ],
  /** Bild (Platzhalter ohne Bild). */
  image: ['M4 5h16a1 1 0 0 1 1 1v12a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1z', 'M3.5 16l5-5 4 4 2.5-2.5 5.5 5', 'M15.5 8.5h.01'],
  /** Strichcode. */
  barcode: ['M4 6v12', 'M7.5 6v12', 'M10 6v12', 'M13.5 6v12', 'M16 6v12', 'M20 6v12'],
} as const satisfies Record<string, readonly string[]>

/** Namen der vorhandenen Sinnbilder. */
export type IconName = keyof typeof paths

interface IconProps extends Omit<SVGAttributes<SVGSVGElement>, 'name' | 'children'> {
  name: IconName
  /** Kantenlänge in Pixeln; 16 in Schaltflächen und Text, 20 für alleinstehende Sinnbilder. */
  size?: number
  /**
   * Beschriftung für Vorlesehilfen. Ohne sie ist das Sinnbild Schmuck und bleibt Vorlesehilfen
   * verborgen – der Regelfall, weil daneben ein Text steht.
   */
  title?: string
}

export function Icon({ name, size = 16, title, className, ...rest }: IconProps) {
  return (
    <svg
      viewBox="0 0 24 24"
      width={size}
      height={size}
      fill="none"
      stroke="currentColor"
      strokeWidth={1.75}
      strokeLinecap="round"
      strokeLinejoin="round"
      focusable="false"
      role={title ? 'img' : undefined}
      aria-label={title}
      aria-hidden={title ? undefined : true}
      className={cx('shrink-0', className)}
      {...rest}
    >
      {paths[name].map((d) => (
        <path key={d} d={d} />
      ))}
    </svg>
  )
}
