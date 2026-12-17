import { useMutation, useQuery } from '@tanstack/react-query'
import { type FormEvent, type JSX, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, FormGrid, Label, Select } from '../../../../components/ui'
import { type PdfPreview, PdfPreviewDialog } from '../../../document/printlayouts/PdfPreviewDialog'
import { catalogApi, wmsGroupsQueryKey } from '../catalog/catalogApi'
import { printInfoSheets } from '../shared/wmsPrintApi'

// Dialog «Artikelinfoblatt» (Entwurf 5.2 Schritt 6, WR-M63): Lagerkunde Pflicht (der der Maske), Gruppe,
// Artikel, «mit Seriennummer» alle / ja / nein (berichtigt: das Original kannte nur ja/nein, FW-23).
// Je Artikel eine A4-Seite; Ausgabe als PDF.

export interface InfoSheetDialogProps {
  clientId: string
  /** Der gewählte Artikel, für «nur dieser Artikel». */
  item: { id: string; number: string; name: string } | null
  onClose: () => void
}

type SerialChoice = 'all' | 'yes' | 'no'

export function InfoSheetDialog({ clientId, item, onClose }: InfoSheetDialogProps): JSX.Element {
  const groups = useQuery({ queryKey: wmsGroupsQueryKey(clientId), queryFn: () => catalogApi.groups(clientId), staleTime: 60_000 })
  const [groupId, setGroupId] = useState('')
  const [onlyItem, setOnlyItem] = useState(item !== null)
  const [serials, setSerials] = useState<SerialChoice>('all')
  const [preview, setPreview] = useState<PdfPreview | null>(null)
  const [warnings, setWarnings] = useState<string[]>([])
  // Mit Hinweisen des Servers bleibt der Dialog stehen, bis der Benutzer das PDF ansehen will.
  const [showPreview, setShowPreview] = useState(false)

  const print = useMutation({
    mutationFn: () =>
      printInfoSheets({
        clientId,
        groupId: onlyItem || groupId === '' ? null : groupId,
        itemId: onlyItem && item !== null ? item.id : null,
        withSerialNumbers: serials === 'all' ? null : serials === 'yes',
      }),
    onSuccess: (result) => {
      setWarnings(result.warnings)
      setPreview({ title: 'Artikelinfoblatt', pdf: result.blob, fileName: result.fileName })
      setShowPreview(result.warnings.length === 0)
    },
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    print.mutate()
  }

  if (preview !== null && showPreview) {
    return <PdfPreviewDialog preview={preview} onClose={onClose} />
  }

  return (
    <Dialog title="Artikelinfoblatt" size="md" dismissible={!print.isPending} onClose={onClose}>
      <form onSubmit={submit} className="flex flex-col gap-3">
        {print.error && (
          <Banner tone="error" card>
            <p>{print.error.message}</p>
          </Banner>
        )}
        {warnings.length > 0 && (
          <Banner tone="warning" card>
            <ul className="list-inside list-disc text-xs">
              {warnings.map((warning) => (
                <li key={warning}>{warning}</li>
              ))}
            </ul>
          </Banner>
        )}
        <FormGrid className="grid-cols-[auto_minmax(0,1fr)] items-center">
          <Label htmlFor="wms-info-item">Artikel</Label>
          <Select id="wms-info-item" value={onlyItem ? 'item' : 'all'} onChange={(event) => setOnlyItem(event.target.value === 'item')}>
            <option value="all">alle Artikel</option>
            {item !== null && (
              <option value="item">
                nur {item.number} {item.name}
              </option>
            )}
          </Select>
          <Label htmlFor="wms-info-group">Gruppe</Label>
          <Select id="wms-info-group" disabled={onlyItem} value={groupId} onChange={(event) => setGroupId(event.target.value)}>
            <option value="">alle</option>
            {(groups.data ?? []).map((group) => (
              <option key={group.id} value={group.id}>
                {group.name.de}
              </option>
            ))}
          </Select>
          <Label htmlFor="wms-info-serials">mit Seriennummer</Label>
          <Select id="wms-info-serials" disabled={onlyItem} value={serials} onChange={(event) => setSerials(event.target.value as SerialChoice)}>
            <option value="all">alle</option>
            <option value="yes">ja</option>
            <option value="no">nein</option>
          </Select>
        </FormGrid>
        <DialogActions>
          <Button onClick={onClose} disabled={print.isPending}>
            Abbrechen
          </Button>
          {preview !== null && <Button onClick={() => setShowPreview(true)}>PDF anzeigen</Button>}
          <Button variant="primary" type="submit" icon="print" disabled={print.isPending}>
            {print.isPending ? 'Erstellt …' : 'Drucken'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
