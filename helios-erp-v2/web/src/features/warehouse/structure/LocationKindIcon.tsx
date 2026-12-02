import type { ReactNode } from 'react'
import type { LocationKind } from './warehouseTypes'

// Sinnbild je Art im Baum (Entwurf «Lager» 8.5): Linien in der Textfarbe, 14 px, ohne eigene Farben.
// Dazu Sinnbilder für Bestand und Belegung. Schmuck neben dem Text, für Vorlesehilfen verborgen.

export type TreeGlyph = LocationKind | 'stock' | 'occupancy'

const paths: Record<TreeGlyph, ReactNode> = {
  // Lagerhaus: Halle mit Giebel und Tor
  1: (
    <>
      <path d="M3 10 12 4l9 6v10H3z" />
      <path d="M8 20v-6h8v6" />
    </>
  ),
  // Stockwerk: zwei Ebenen
  2: (
    <>
      <path d="m12 4 9 4-9 4-9-4z" />
      <path d="m3 13 9 4 9-4" />
    </>
  ),
  // Gestell: Rahmen mit Böden
  3: (
    <>
      <path d="M5 3v18M19 3v18" />
      <path d="M5 8h14M5 14h14M5 20h14" />
    </>
  ),
  // Fach: offener Kasten
  4: (
    <>
      <path d="M4 7h16v12H4z" />
      <path d="M4 11h16" />
    </>
  ),
  // Container: Quader mit Rippen
  5: (
    <>
      <path d="M3 7h18v11H3z" />
      <path d="M7 7v11M11 7v11M15 7v11M19 7v11" />
    </>
  ),
  // Liftvan: Kiste auf Palette
  6: (
    <>
      <path d="M5 5h14v10H5z" />
      <path d="M3 18h18M6 18v2M12 18v2M18 18v2" />
    </>
  ),
  // Bestand: Karton
  stock: (
    <>
      <path d="m12 3 8 4v10l-8 4-8-4V7z" />
      <path d="m4 7 8 4 8-4M12 11v10" />
    </>
  ),
  // Belegung: Person
  occupancy: (
    <>
      <circle cx="12" cy="8" r="3.5" />
      <path d="M5 20c1-4 4-6 7-6s6 2 7 6" />
    </>
  ),
}

export function LocationKindIcon({ glyph }: { glyph: TreeGlyph }) {
  return (
    <svg
      viewBox="0 0 24 24"
      width={14}
      height={14}
      fill="none"
      stroke="currentColor"
      strokeWidth={1.75}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
      className="shrink-0 text-ink-subtle"
    >
      {paths[glyph]}
    </svg>
  )
}
