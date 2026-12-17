import { useMutation } from '@tanstack/react-query'
import { type JSX, useRef, useState } from 'react'
import { Badge, Banner, Button, Dialog, DialogActions, Field, FieldHint, Label, SectionTitle, Textarea } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { readFileAsBase64 } from '../../../document/printlayouts/printLayoutApi'
import { type WmsItem, wmsItemApi, wmsItemLimits, wmsPictureTypes } from './wmsItemApi'

// Bereich «Bilder» im Reiter «Allgemein» (Original `WCTX/Item:652-708`; Entwurf 2.12, WR-M14): Streifen
// mit Vorschaubildern (96 px), darunter links die Bildbeschreibung (Beschreibung, Dateiname, Datentyp),
// rechts das grosse Bild. «Bild hinzufügen» lädt eine Datei mit Beschreibung hoch (JPEG, PNG, GIF, BMP,
// höchstens 10 MB); «Bild löschen» mit Rückfrage. Das erste Bild ist das Vorschaubild für Infoblatt,
// Scanner und Portal. Beschreibung und Reihenfolge eines gespeicherten Bilds lassen sich nicht ändern:
// Teil 1 bietet dafür keine Route (offen).

export interface ItemPicturesPanelProps {
  /** Der gespeicherte Artikel; `null` bei einem neuen. */
  item: WmsItem | null
  canEdit: boolean
  onItemChanged: (item: WmsItem) => void
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function ItemPicturesPanel({ item, canEdit, onItemChanged }: ItemPicturesPanelProps): JSX.Element {
  const pictures = item?.pictures ?? []
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [pending, setPending] = useState<File | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const fileInput = useRef<HTMLInputElement>(null)
  const selected = pictures.find((picture) => picture.id === selectedId) ?? pictures[0] ?? null

  const remove = useMutation({
    mutationFn: async (pictureId: string) => {
      if (item === null) {
        throw new ApiError(0, 'helios.client.no_item', 'Kein Artikel gewählt.', [])
      }
      await wmsItemApi.removePicture(item.id, pictureId)
      return wmsItemApi.get(item.id)
    },
    onSuccess: (updated) => {
      setError(null)
      setSelectedId(null)
      onItemChanged(updated)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const chooseFile = (file: File | undefined) => {
    if (file === undefined) {
      return
    }
    if (!(wmsPictureTypes as readonly string[]).includes(file.type)) {
      setError(new ApiError(0, 'helios.client.picture_type', 'Nur Bilder im Format JPEG, PNG, GIF oder BMP.', []))
      return
    }
    if (file.size > wmsItemLimits.pictureBytes) {
      setError(new ApiError(0, 'helios.client.picture_size', 'Ein Bild darf höchstens 10 MB gross sein.', []))
      return
    }
    setError(null)
    setPending(file)
  }

  return (
    <section aria-labelledby="wms-item-pictures" className="flex min-h-0 flex-1 flex-col px-4 py-3">
      <div className="flex items-center gap-2">
        <SectionTitle id="wms-item-pictures" className="mb-0 flex-1" addon={<Badge>{pictures.length}</Badge>}>
          Bilder
        </SectionTitle>
        <Button
          size="sm"
          icon="upload"
          disabled={item === null || !canEdit || pictures.length >= wmsItemLimits.pictures}
          title={item === null ? 'Zuerst den Artikel speichern' : undefined}
          onClick={() => fileInput.current?.click()}
        >
          Bild hinzufügen
        </Button>
        <Button
          size="sm"
          variant="ghost-danger"
          icon="trash"
          disabled={selected === null || !canEdit || remove.isPending}
          onClick={() => {
            if (selected !== null && window.confirm(`Soll das Bild «${selected.fileName || selected.description}» gelöscht werden?`)) {
              remove.mutate(selected.id)
            }
          }}
        >
          Bild löschen
        </Button>
        <input
          ref={fileInput}
          type="file"
          hidden
          accept={wmsPictureTypes.join(',')}
          onChange={(event) => {
            chooseFile(event.target.files?.[0])
            event.target.value = ''
          }}
        />
      </div>
      {error && (
        <Banner tone="error" card className="mt-2">
          <p>{error.message}</p>
        </Banner>
      )}
      {item === null || pictures.length === 0 ? (
        <p className="mt-2 text-sm text-ink-subtle">{item === null ? 'Bilder lassen sich nach dem Speichern des Artikels hinzufügen.' : 'Kein Bild.'}</p>
      ) : (
        <>
          <div className="mt-2 flex shrink-0 gap-2 overflow-x-auto pb-1" role="listbox" aria-label="Bilder des Artikels">
            {pictures.map((picture, index) => {
              const isSelected = picture.id === selected?.id
              return (
                <button
                  key={picture.id}
                  type="button"
                  role="option"
                  aria-selected={isSelected}
                  title={index === 0 ? 'Vorschaubild' : picture.fileName}
                  onClick={() => setSelectedId(picture.id)}
                  className={`size-24 shrink-0 overflow-hidden rounded-control border bg-surface-muted ${isSelected ? 'border-brand-600 ring-2 ring-brand-600/30' : 'border-line'}`}
                >
                  <img src={wmsItemApi.pictureUrl(item.id, picture.id)} alt={picture.description || picture.fileName} loading="lazy" className="size-full object-contain" />
                </button>
              )
            })}
          </div>
          {selected !== null && (
            <div className="mt-2 grid min-h-0 flex-1 grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)] gap-4">
              <dl className="min-w-0 text-sm">
                <dt className="text-xs text-ink-muted">Beschreibung</dt>
                <dd className="mb-2 whitespace-pre-wrap break-words">{selected.description || <span className="text-ink-subtle">–</span>}</dd>
                <dt className="text-xs text-ink-muted">Dateiname</dt>
                <dd className="mb-2 break-all">{selected.fileName}</dd>
                <dt className="text-xs text-ink-muted">Datentyp</dt>
                <dd>{selected.contentType}</dd>
                {selected.id === pictures[0]?.id && <FieldHint>Vorschaubild für Infoblatt, Scanner und Portal</FieldHint>}
              </dl>
              <div className="min-h-0 overflow-hidden rounded-control border border-line bg-surface-muted">
                <img src={wmsItemApi.pictureUrl(item.id, selected.id)} alt={selected.description || selected.fileName} className="size-full object-contain" />
              </div>
            </div>
          )}
        </>
      )}
      {pending !== null && item !== null && (
        <UploadDialog
          itemId={item.id}
          file={pending}
          onClose={() => setPending(null)}
          onUploaded={(updated) => {
            setPending(null)
            setError(null)
            setSelectedId(updated.pictures[updated.pictures.length - 1]?.id ?? null)
            onItemChanged(updated)
          }}
        />
      )}
    </section>
  )
}

function UploadDialog({ itemId, file, onClose, onUploaded }: { itemId: string; file: File; onClose: () => void; onUploaded: (item: WmsItem) => void }) {
  const [description, setDescription] = useState('')
  const upload = useMutation({
    mutationFn: async () => {
      const content = await readFileAsBase64(file)
      return wmsItemApi.addPicture(itemId, { fileName: file.name, contentType: file.type, description: description.trim(), content })
    },
    onSuccess: onUploaded,
  })
  return (
    <Dialog title="Bild hinzufügen" size="md" dismissible={!upload.isPending} onClose={onClose}>
      {upload.error && (
        <Banner tone="error" card>
          <p>{upload.error.message}</p>
        </Banner>
      )}
      <p className="text-sm">
        <span className="text-ink-muted">Datei:</span> {file.name}
      </p>
      <div>
        <Label htmlFor="wms-picture-description" stacked>
          Beschreibung
        </Label>
        <Field>
          <Textarea
            id="wms-picture-description"
            rows={3}
            autoFocus
            maxLength={wmsItemLimits.pictureDescription}
            value={description}
            onChange={(event) => setDescription(event.target.value)}
          />
        </Field>
      </div>
      <DialogActions>
        <Button onClick={onClose} disabled={upload.isPending}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={upload.isPending} onClick={() => upload.mutate()}>
          {upload.isPending ? 'Lädt hoch …' : 'Hochladen'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
