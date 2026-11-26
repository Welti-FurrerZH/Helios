const rateFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 4, maximumFractionDigits: 4 })

/** Kurs mit vier Nachkommastellen, z. B. «0.9428». */
export function formatRate(value: number): string {
  return rateFormat.format(value)
}

/** ISO-Datum (JJJJ-MM-TT) als «TT.MM.JJJJ». */
export function formatDate(isoDate: string): string {
  const [year, month, day] = isoDate.split('-')
  return year && month && day ? `${day}.${month}.${year}` : isoDate
}

/** Heutiges Datum als ISO-Datum in Ortszeit. */
export function todayIso(): string {
  const now = new Date()
  const month = String(now.getMonth() + 1).padStart(2, '0')
  const day = String(now.getDate()).padStart(2, '0')
  return `${now.getFullYear()}-${month}-${day}`
}
