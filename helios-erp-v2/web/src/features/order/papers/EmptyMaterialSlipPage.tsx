import { useQuery } from '@tanstack/react-query'
import { type FormEvent, useEffect, useEffectEvent, useId, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { Banner, Button, Card, Field, FieldHint, FormGrid, Label, MainPane, NumberInput, Screen, ScreenTitle, Toolbar } from '../../../components/ui'
import { useAuth } from '../../auth/authContext'
import { fetchEmptyMaterialSlip, paperListApi, paperListCapabilitiesQueryKey, paperListLimits, paperListPermissions } from './paperListApi'
import { PaperPdfBanner } from './PaperPdfBanner'
import { usePaperPdf } from './usePaperPdf'

// Maske «Materialschein (leer) drucken» (Original: Context «PrintEmptyNoteOfMaterial», kleines Fenster
// 280 × 140; Entwurf «Materialschein» 2.3, 2.5). Wie im Original: «Anzahl Kopien» (mindestens 1,
// Vorgabe 1) und «Drucken». Das Formular «Material» trägt alle Artikel mit dem Kennzeichen «drucken
// auf Materialschein (leer)», ohne Mengen, zum Ausfüllen von Hand. Es entsteht als PDF in einem neuen
// Reiter; Drucken ändert nichts.
//
// Abweichungen (Entwurf A-Ms-04): Die Anzahl Kopien wirkt (im Original ohne Wirkung, F-Ms-03),
// höchstens 50; «Abbrechen» entfällt (die Registerkarte schliesst die Maske).

/** «3» → 3; leer, keine ganze Zahl oder ausserhalb von 1 bis 50 → null. */
function parseCopies(text: string): number | null {
  const trimmed = text.trim()
  if (!/^\d{1,3}$/.test(trimmed)) {
    return null
  }
  const copies = Number(trimmed)
  return copies >= 1 && copies <= paperListLimits.maxCopies ? copies : null
}

export function EmptyMaterialSlipPage({ active }: ScreenProps) {
  const uid = useId()
  const { hasPermission } = useAuth()
  const canPrint = hasPermission(paperListPermissions.emptyMaterialSlipsView)
  const [copiesText, setCopiesText] = useState('1')
  const [inputError, setInputError] = useState<string | null>(null)
  const pdf = usePaperPdf()

  // Nur für den Hinweis, dass der Artikelstamm fehlt (nach dem Drucken steht er beim PDF); ein Fehler dieser Abfrage hindert das Drucken nicht.
  const capabilitiesQuery = useQuery({
    queryKey: paperListCapabilitiesQueryKey,
    queryFn: () => paperListApi.capabilities(),
    enabled: canPrint,
    staleTime: 5 * 60_000,
    retry: false,
  })

  /** Erzeugt das PDF; muss im Klick laufen, damit der Browser den neuen Reiter zulässt. */
  const print = () => {
    if (!canPrint || pdf.busy) {
      return
    }
    const copies = parseCopies(copiesText)
    if (copies === null) {
      setInputError(`Bitte eine ganze Zahl von 1 bis ${paperListLimits.maxCopies} angeben.`)
      return
    }
    setInputError(null)
    pdf.start({ title: 'Materialschein (leer)', marked: false, fetch: () => fetchEmptyMaterialSlip(copies) })
  }

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    print()
  }

  // Ctrl+P druckt – nur in der sichtbaren Maske.
  const onPrintShortcut = useEffectEvent(print)
  useEffect(() => {
    if (!active) {
      return undefined
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 'p') {
        event.preventDefault()
        onPrintShortcut()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active])

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Materialschein (leer) drucken</ScreenTitle>
      </Toolbar>

      {!canPrint && (
        <Banner tone="neutral" role="status">
          <p className="font-medium">Für die Maske «Materialschein (leer) drucken» fehlt das Leserecht.</p>
        </Banner>
      )}
      {canPrint && capabilitiesQuery.data?.emptySlipItems === false && pdf.created === null && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der Artikelstamm ist nicht angeschlossen; der Schein entsteht ohne Materialliste.</p>
        </Banner>
      )}

      <MainPane scroll padded>
        <div className="mx-auto mt-4 flex w-full max-w-sm flex-col gap-3">
          <Card as="form" padded onSubmit={onSubmit} noValidate>
            <FormGrid as="fieldset" disabled={!canPrint || pdf.busy} className="grid-cols-[auto_minmax(0,1fr)]">
              <Label htmlFor={`${uid}-copies`}>Anzahl Kopien</Label>
              <Field error={inputError ?? undefined}>
                <NumberInput
                  id={`${uid}-copies`}
                  className="w-20"
                  inputMode="numeric"
                  autoComplete="off"
                  maxLength={3}
                  aria-required="true"
                  invalid={inputError !== null}
                  value={copiesText}
                  onChange={(event) => {
                    setCopiesText(event.target.value)
                    setInputError(null)
                  }}
                />
              </Field>
            </FormGrid>
            <FieldHint className="mt-2">Das PDF öffnet sich in einem neuen Reiter des Browsers.</FieldHint>
            <div className="mt-3 flex justify-end">
              <Button type="submit" variant="primary" icon="print" disabled={!canPrint || pdf.busy} title="Drucken (Ctrl+P)">
                {pdf.busy ? 'Erstellt …' : 'Drucken'}
              </Button>
            </div>
          </Card>
          <PaperPdfBanner card created={pdf.created} error={pdf.error} onClose={pdf.reset} />
        </div>
      </MainPane>
    </Screen>
  )
}
