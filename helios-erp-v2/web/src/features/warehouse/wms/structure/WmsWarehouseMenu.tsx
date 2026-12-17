import { type JSX, useEffect, useRef, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, ToolbarButton } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import type { WarehouseNodeRef } from '../../structure/warehouseTypes'
import { printBinLabels, type WmsPrintResult } from '../shared/wmsPrintApi'
import { wmsStructurePermissions } from './wmsStructureApi'

// WMS-Zusatz der Werkzeugleiste der Maske «Lager» nach «Drucken» (Entwurf Teil 2 2.12, 5.7; Einsatzstelle
// in `WarehousePage.tsx`, eingetragen vom Koordinator). Nach dem Grundsatz C-097 bleibt davon nur
// «Lagerplatz-Etiketten» (Original: Auswahl 6 im Druckdialog des Lagers,
// `RPW/dlgWarehouseSelectPrintlist_2.cs:94-95`): PDF des gewählten Orts und aller Fächer darunter
// (WR-M62), Hinweise zu Fächern ohne Platzcode im Dialog. «WMS-Angaben», «Fächer generieren» und
// «Fächer im Regal löschen» entfallen (keine Maske, Prozeduren ohne Aufrufer, `WCTX/Warehouse:1221-1252`,
// FW-13, FW-14); «Lagerauftrag abschliessen» steht wie im Original nur im Dialog «aus Auftrag
// übernehmen» (`WmsCloseTaskButton`, `WCTX/Warehouse:735`). Ob der Ort unter einem WMS-Lagerhaus
// liegt, prüft der Server.

export interface WmsWarehouseMenuProps {
  /** Gewählter Knoten des Baums oder Zeile der Inhaltsliste. */
  selectedNode: WarehouseNodeRef | null
  /** Nach einer Änderung der Struktur (hier keine; für die Einsatzstelle unverändert). */
  onChanged: () => void
}

/** So lange bleibt ein erzeugtes PDF erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

interface Created extends WmsPrintResult {
  url: string
  shown: boolean
}

export function WmsWarehouseMenu({ selectedNode }: WmsWarehouseMenuProps): JSX.Element {
  const { hasPermission } = useAuth()
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const [created, setCreated] = useState<Created | null>(null)
  const urls = useRef<string[]>([])

  useEffect(
    () => () => {
      const pending = urls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  if (!hasPermission(wmsStructurePermissions.binLabels)) {
    return <></>
  }

  // Ein Ort (Lagerhaus bis Fach); Bestand und Belegung zählen über ihr Fach; Container und Liftvan haben keine Etiketten.
  const locationId = selectedNode === null ? null : typeof selectedNode.kind === 'number' && selectedNode.kind > 4 ? null : selectedNode.locationId

  const print = async () => {
    if (locationId === null || busy) {
      return
    }
    setBusy(true)
    setFailure(null)
    setCreated(null)
    // Den Reiter jetzt öffnen, solange der Klick gilt; danach blockiert der Browser ein neues Fenster.
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = 'Lagerplatz-Etiketten'
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    try {
      const pdf = await printBinLabels(locationId)
      const url = URL.createObjectURL(pdf.blob)
      urls.current.push(url)
      const shown = opened !== null && !opened.closed
      if (shown) {
        opened.location.href = url
      }
      if (!shown || pdf.warnings.length > 0) {
        setCreated({ ...pdf, url, shown })
      }
    } catch (error) {
      opened?.close()
      setFailure(messageOf(error))
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <ToolbarButton
        icon="print"
        disabled={locationId === null || busy}
        title={locationId === null ? 'Zuerst einen Ort im Baum wählen (Lagerhaus, Stockwerk, Gestell oder Fach).' : 'Etiketten des Orts und aller Fächer darunter (WMS)'}
        onClick={() => void print()}
      >
        {busy ? 'Erstellt …' : 'Lagerplatz-Etiketten'}
      </ToolbarButton>
      {(failure !== null || created !== null) && (
        <Dialog
          title="Lagerplatz-Etiketten"
          size="md"
          onClose={() => {
            setFailure(null)
            setCreated(null)
          }}
        >
          {failure !== null && <Banner tone="error">{failure}</Banner>}
          {created !== null && (
            <>
              {!created.shown && <p>Der Browser hat das neue Fenster gesperrt; «PDF öffnen» zeigt die Etiketten.</p>}
              {created.warnings.length > 0 && (
                <Banner tone="warning">
                  <p className="font-medium">Hinweise</p>
                  <ul className="mt-1 max-h-48 list-disc overflow-auto pl-5 text-sm">
                    {created.warnings.map((warning) => (
                      <li key={warning}>{warning}</li>
                    ))}
                  </ul>
                </Banner>
              )}
            </>
          )}
          <DialogActions>
            {created !== null && (
              <Button icon="preview" onClick={() => window.open(created.url, '_blank')}>
                PDF öffnen
              </Button>
            )}
            <Button
              variant="primary"
              onClick={() => {
                setFailure(null)
                setCreated(null)
              }}
            >
              Schliessen
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </>
  )
}
