// Schreibweise der Auftragsnummer wie im Original (`udf_ORDE_FormatOrderNo`) und auf dem Server
// (`OrderNumbering.Format`): Bereichsnummer, Bindestrich, laufende Nummer fünfstellig.
// 30000001 → «300-00001». Ohne Nummer (null, 0 oder kleiner) leer.

const blockSize = 100_000

export function formatOrderNumber(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value) || value <= 0) {
    return ''
  }
  const department = Math.floor(value / blockSize)
  const serial = value % blockSize
  return `${department}-${String(serial).padStart(5, '0')}`
}
