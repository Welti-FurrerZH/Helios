import { Banner, BannerAction } from '../../../components/ui'
import type { ApiError } from '../../../lib/api'
import type { CreatedPaperPdf } from './usePaperPdf'

// Meldungen zum Erzeugen eines PDF in den Materialschein-Masken: der Fehler des Servers oder das
// erzeugte PDF mit Seitenzahl, Vermerk und den Hinweisen des Servers (je Etappe, Entwurf 5).
// «PDF öffnen» und «Herunterladen» zeigen das PDF auch dann, wenn der Browser den neuen Reiter blockiert hat.

export interface PaperPdfBannerProps {
  created: CreatedPaperPdf | null
  error: ApiError | null
  /** Nimmt die Meldung weg. */
  onClose: () => void
  /** Als Karte im Inhalt statt als Streifen unter der Werkzeugleiste. */
  card?: boolean
}

function download(pdf: CreatedPaperPdf) {
  const link = document.createElement('a')
  link.href = pdf.url
  link.download = pdf.fileName
  document.body.append(link)
  link.click()
  link.remove()
}

export function PaperPdfBanner({ created, error, onClose, card = false }: PaperPdfBannerProps) {
  if (error !== null) {
    return (
      <Banner tone="error" role="alert" card={card} action={<BannerAction onClick={onClose}>Schliessen</BannerAction>}>
        <p className="font-medium">{error.message}</p>
        {error.details.length > 1 && (
          <ul className="mt-1 list-inside list-disc text-xs">
            {error.details.map((detail) => (
              <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
            ))}
          </ul>
        )}
      </Banner>
    )
  }
  if (created === null) {
    return null
  }
  return (
    <Banner tone={created.warnings.length > 0 ? 'warning' : 'success'} role="status" card={card} action={<BannerAction onClick={onClose}>Schliessen</BannerAction>}>
      <p className="font-medium break-words">
        {created.fileName} ({created.pageCount} {created.pageCount === 1 ? 'Seite' : 'Seiten'}){created.marked ? ' – als gedruckt vermerkt' : ''}
      </p>
      {created.warnings.length > 0 && (
        <ul className="mt-1 max-h-32 list-inside list-disc overflow-auto text-xs">
          {created.warnings.map((warning, index) => (
            <li key={`${index}-${warning}`}>{warning}</li>
          ))}
        </ul>
      )}
      {!created.shown && <p className="mt-1 text-xs">Der Browser hat den neuen Reiter blockiert: «PDF öffnen» zeigt das PDF.</p>}
      <div className="mt-1 flex flex-wrap gap-x-4 gap-y-1">
        <BannerAction onClick={() => window.open(created.url, '_blank')}>PDF öffnen</BannerAction>
        <BannerAction onClick={() => download(created)}>Herunterladen</BannerAction>
      </div>
    </Banner>
  )
}
