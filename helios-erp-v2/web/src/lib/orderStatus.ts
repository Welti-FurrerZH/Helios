// Bezeichnung eines Status von Auftrag, Etappe oder Position.
//
// Die Bezeichnungen stehen in der Typenliste (Typ 1092). Drei Status der Etappe setzt der Druck der
// Auftragspapiere, ohne dass die Typenliste sie führt (das Original zeigt dafür ein leeres Feld):
// 20 nach dem Rüstschein, 22 nach dem Lieferschein, 26 nach dem Auftragsschein. Für sie gilt die
// Bezeichnung hier, solange die Typenliste keine eigene nennt.

const printedStatusNames: Readonly<Record<number, string>> = {
  20: 'Rüstschein gedruckt',
  22: 'Lieferschein gedruckt',
  26: 'Auftragsschein gedruckt',
}

/** Bezeichnung des Status `number`; leer bei 0, sonst aus der Typenliste, den Druck-Status oder «Nr. n». */
export function orderStatusLabel(values: readonly { number: number; name: string }[], number: number): string {
  if (number === 0) {
    return ''
  }
  return values.find((value) => value.number === number)?.name ?? printedStatusNames[number] ?? `Nr. ${number}`
}
