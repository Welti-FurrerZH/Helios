import { useEffect, useState } from 'react'
import { Button, Dialog, DialogActions, FieldHint, Spinner } from '../../../components/ui'

// Vorschau eines PDF der API im Browser: Dialog mit eingebettetem PDF, «In neuem Fenster öffnen»,
// «Herunterladen», «Schliessen». Gebraucht von den Masken «Drucklayout» und «Druckvorlage».
//
// Das PDF kommt als Blob vom eigenen Server und wird über eine Objekt-Adresse (blob:) gezeigt. Die
// API selbst lässt sich nicht einbetten (X-Frame-Options DENY); eine blob:-Adresse gehört zur
// Anwendung und ist davon nicht betroffen.

/** Ein geladenes PDF der Vorschau. */
export interface PdfPreview {
  /** Titel des Dialogs, z. B. «Vorschau: Standard». */
  title: string
  pdf: Blob
  /** Name beim Herunterladen. */
  fileName: string
}

export interface PdfPreviewDialogProps {
  preview: PdfPreview
  onClose: () => void
}

/** Dateiname einer Vorschau: «Vorschau {Name}.pdf» ohne Zeichen, die ein Dateiname nicht enthalten darf. */
export function previewFileName(name: string): string {
  const clean = name.replace(/[\\/:*?"<>|]/g, '_').replace(/\s+/g, ' ').trim()
  return `Vorschau ${clean === '' ? 'Entwurf' : clean.slice(0, 90)}.pdf`
}

export function PdfPreviewDialog({ preview, onClose }: PdfPreviewDialogProps) {
  // Die Objekt-Adresse entsteht im Effekt und wird beim Schliessen wieder freigegeben.
  const [url, setUrl] = useState<string | null>(null)
  useEffect(() => {
    const next = URL.createObjectURL(preview.pdf)
    setUrl(next)
    return () => {
      URL.revokeObjectURL(next)
    }
  }, [preview.pdf])

  const openInWindow = () => {
    if (url !== null) {
      window.open(url, '_blank', 'noopener')
    }
  }

  const download = () => {
    if (url === null) {
      return
    }
    const link = document.createElement('a')
    link.href = url
    link.download = preview.fileName
    link.rel = 'noopener'
    document.body.append(link)
    link.click()
    link.remove()
  }

  return (
    <Dialog title={preview.title} size="lg" onClose={onClose}>
      {url === null ? (
        <div className="flex h-[70vh] items-center justify-center">
          <Spinner label="Lädt …" />
        </div>
      ) : (
        <iframe title={preview.title} src={url} className="h-[70vh] w-full rounded-control border border-line bg-surface-muted" />
      )}
      <FieldHint className="mt-0">Musteradresse, Mustertext und Mustertabelle zeigen, wie ein gedrucktes Dokument aussieht. Es wird nichts gespeichert.</FieldHint>
      <DialogActions>
        <Button icon="preview" onClick={openInWindow} disabled={url === null}>
          In neuem Fenster öffnen
        </Button>
        <Button icon="download" onClick={download} disabled={url === null}>
          Herunterladen
        </Button>
        <Button variant="primary" onClick={onClose}>
          Schliessen
        </Button>
      </DialogActions>
    </Dialog>
  )
}
