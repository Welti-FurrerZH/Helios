import type { TimeUnit } from '../timeline'

// Masse der Tafel (Entwurf Disposition 8.4, «Masse»): Zeilenhöhe 24 px, Zeilenkopf 200 px (ab breiter
// Mitte 280 px), «Mobil transfer» und «GS» je 28 px. Die Ressourcenzeilen tragen links dieselbe
// Breite (Name und «Benachrichtigt»), damit die Zeitachsen beider Raster untereinander stehen.

export const rowHeight = 24
export const headerHeight = 36
export const flagWidth = 28
/** Breite der beiden schmalen Spalten zusammen. */
export const flagsWidth = flagWidth * 2
/** Höhe eines Kärtchens der Wochenansicht samt Abstand. */
export const cardHeight = 44
/** Mindestbreite einer Tagesspalte der Wochenansicht. */
export const weekDayMinWidth = 112

/** Breite des Zeilenkopfs nach der Breite des mittleren Bereichs. */
export const headWidthFor = (middleWidth: number): number => (middleWidth >= 1000 ? 280 : 200)

/** Beschriftung der Zoomstufen (Menü «Ansicht» des Originals: 15/30 Minuten, 1/3 Stunden; dazu 6 und 12 Stunden). */
export const unitLabels: Record<TimeUnit, string> = { 15: '15 Min.', 30: '30 Min.', 60: '1 Std.', 180: '3 Std.', 360: '6 Std.', 720: '12 Std.' }

/** Ziel-Attribute für das Fallenlassen: Etappe und Tag. */
export const dropTaskAttribute = 'data-drop-task'
export const dropDayAttribute = 'data-drop-day'
