import { useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Banner, BannerAction, Icon } from '../../../../../../components/ui'
import { signal } from '../feedback'
import { ScannerScreen } from '../frame'
import { type ScanEvent, ScanField } from '../ScanField'
import { failureText, scannerApi, type ScannerInfo, scannerKeys, withOneRetry } from '../scannerApi'
import { formatQuantity, noConnectionScanText } from '../scannerLogic'
import { ItemPicture, LabelValue, Loading, MessageLine, type PageMessage } from '../ui'

// «Lagerinformation» (Entwurf «Scanner-App» 5.10, WR-S44, WR-S45; `WarehouseInfoPage`, `ItemDetailPage`): Code →
// Bild und Angaben; Lagerplatz → Artikel im Fach mit Bild, Anzahl und Seriennummern; Tippen → Artikeldetail.
// Keine Scanliste; Code 39 gilt hier (WR-S11).

export function InfoPage() {
  const [info, setInfo] = useState<ScannerInfo | null>(null)
  const [message, setMessage] = useState<PageMessage | null>(null)
  const [busy, setBusy] = useState(false)
  const [detail, setDetail] = useState<string | null>(null)
  const latest = useRef(0)

  const lookUp = async (scan: ScanEvent) => {
    const ticket = latest.current + 1
    latest.current = ticket
    setBusy(true)
    try {
      const found = await withOneRetry(() => scannerApi.info(scan.text.trim(), scan.symbology))
      if (ticket !== latest.current) {
        return
      }
      setDetail(null)
      if (found.kind === 'code' || found.kind === 'bin') {
        signal('ok')
        setInfo(found)
        setMessage(found.message ? { tone: 'info', text: found.message } : null)
      } else {
        signal('error')
        setInfo(null)
        setMessage({ tone: 'error', text: found.message || 'Seriennummer wurde noch nicht erfasst' })
      }
    } catch (failure) {
      if (ticket === latest.current) {
        signal('error')
        setMessage({ tone: 'error', text: failureText(failure, noConnectionScanText) })
      }
    } finally {
      if (ticket === latest.current) {
        setBusy(false)
      }
    }
  }

  if (detail) {
    return <ItemDetail itemId={detail} onBack={() => setDetail(null)} />
  }

  return (
    <ScannerScreen title="Lagerinformation">
      <ScanField onScan={(scan) => void lookUp(scan)} />
      <MessageLine message={message} onClose={() => setMessage(null)} />
      {busy && <Loading text="Wird gesucht …" />}
      {!busy && !info && (
        <div className="flex flex-col items-center gap-3 px-4 py-10 text-center text-ink-muted">
          <Icon name="barcode" size={48} />
          <p className="text-base">Seriennummer oder Lagerplatzetikette scannen</p>
        </div>
      )}
      {!busy && info?.kind === 'code' && info.item && (
        <div className="flex flex-col gap-3 p-3">
          <ItemPicture itemId={info.item.itemId} hasPicture={info.item.hasPicture} />
          <dl className="rounded-card border border-line bg-surface px-3 py-2 text-base">
            <LabelValue label="Serien-Nr.:">
              <span className="break-all">{info.serialNumber}</span>
            </LabelValue>
            <LabelValue label="Artikel-Nr.:">{info.item.number}</LabelValue>
            <LabelValue label="Artikel:">{info.item.name}</LabelValue>
            <LabelValue label="Lagerkunde:">{info.item.clientName}</LabelValue>
            <LabelValue label="B/L/H:">{info.item.dimensions}</LabelValue>
            <LabelValue label="Farbe:">{info.item.color}</LabelValue>
            <LabelValue label="Material:">{info.item.material}</LabelValue>
            <LabelValue label="Lagerort:">{info.locationCode}</LabelValue>
          </dl>
        </div>
      )}
      {!busy && info?.kind === 'bin' && (
        <>
          <p className="border-b border-line bg-surface px-3 py-2 text-base">
            <span className="text-ink-muted">Lagerplatz: </span>
            <span className="break-all font-semibold text-ink">{info.locationCode}</span>
          </p>
          {info.binItems.length === 0 ? (
            <p className="px-4 py-8 text-center text-base text-ink-muted">Keine Artikel in diesem Fach.</p>
          ) : (
            <ul>
              {info.binItems.map((entry) => (
                <li key={entry.item.itemId} className="border-b border-line bg-surface">
                  <button
                    type="button"
                    onClick={() => setDetail(entry.item.itemId)}
                    className="flex min-h-12 w-full items-start gap-3 px-3 py-2 text-left hover:bg-surface-hover focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus"
                  >
                    <ItemPicture itemId={entry.item.itemId} hasPicture={entry.item.hasPicture} size="sm" />
                    <div className="min-w-0 flex-1">
                      <div className="flex items-baseline gap-2">
                        <span className="min-w-0 flex-1 truncate font-semibold text-ink">{entry.item.number}</span>
                        <span className="shrink-0 font-semibold tabular-nums text-ink">{formatQuantity(entry.quantity)}x</span>
                      </div>
                      <p className="truncate text-sm text-ink-muted">{entry.item.name}</p>
                      {entry.serialNumbers.length > 0 && <p className="mt-0.5 break-all text-sm text-ink">{entry.serialNumbers.join(', ')}</p>}
                    </div>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </ScannerScreen>
  )
}

/** Artikeldetail (`ItemDetailPage`): Bild, «Artikel-Nr.:», «Artikel:», «B/L/H:», «Farbe:», «Material:». */
function ItemDetail({ itemId, onBack }: { itemId: string; onBack: () => void }) {
  const card = useQuery({ queryKey: scannerKeys.item(itemId), queryFn: () => scannerApi.item(itemId) })
  return (
    <ScannerScreen title={card.data?.name || 'Artikel'} onBack={onBack}>
      {card.isPending ? (
        <Loading />
      ) : card.isError ? (
        <Banner tone="error" action={<BannerAction onClick={() => void card.refetch()}>Erneut versuchen</BannerAction>}>
          <p className="font-medium">{failureText(card.error)}</p>
        </Banner>
      ) : (
        <div className="flex flex-col gap-3 p-3">
          <ItemPicture itemId={card.data.itemId} hasPicture={card.data.hasPicture} />
          <dl className="rounded-card border border-line bg-surface px-3 py-2 text-base">
            <LabelValue label="Artikel-Nr.:">{card.data.number}</LabelValue>
            <LabelValue label="Artikel:">{card.data.name}</LabelValue>
            <LabelValue label="B/L/H:">{card.data.dimensions}</LabelValue>
            <LabelValue label="Farbe:">{card.data.color}</LabelValue>
            <LabelValue label="Material:">{card.data.material}</LabelValue>
          </dl>
        </div>
      )}
    </ScannerScreen>
  )
}
