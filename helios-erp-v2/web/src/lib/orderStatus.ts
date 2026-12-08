// Bezeichnung eines Status von Auftrag, Etappe oder Position.
//
// Die Bezeichnungen stehen in der Typenliste (Typ 1092). Vier Status setzen das Bereitstellen, das
// Lager und der Druck der Auftragspapiere; für sie gilt die feste Bezeichnung hier und geht der
// Typenliste vor (Entwurf «Materialschein» 8.5, F-Ms-14): Die Typenliste führt 20, 22 und 26 nicht
// (das Original zeigt dafür ein leeres Feld) und nennt 21 «Auftrag bestätigt», obwohl 21 an Etappe
// und Position den gebuchten Lagerausgang bedeutet.
//
// Die feste Bezeichnung gilt überall, wo diese Funktion den Status nennt, auch im Kopf des Auftrags.
// Dort setzt weder das Original noch der Nachbau 21; in den Altdaten tragen aber zwei Auftragsköpfe
// den Status 21 (Export `tblOrder` vom 25.11.2026). Sie lesen sich nach der Übernahme «Lagerausgang
// gebucht» statt «Auftrag bestätigt». Auswahllisten, die die Typenliste 1092 unmittelbar zeigen (z. B.
// ein Statusfilter), nennen 21 weiterhin mit dem Namen der Typenliste.

const fixedStatusNames: Readonly<Record<number, string>> = {
  20: 'Material bereitgestellt',
  21: 'Lagerausgang gebucht',
  22: 'Lieferschein gedruckt',
  26: 'Auftragsschein gedruckt',
}

/** Bezeichnung des Status `number`; leer bei 0, sonst die feste Bezeichnung, die der Typenliste oder «Nr. n». */
export function orderStatusLabel(values: readonly { number: number; name: string }[], number: number): string {
  if (number === 0) {
    return ''
  }
  return fixedStatusNames[number] ?? values.find((value) => value.number === number)?.name ?? `Nr. ${number}`
}
