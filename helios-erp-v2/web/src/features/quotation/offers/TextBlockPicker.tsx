import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { RichTextView } from '../../../components/richtext/RichTextView'
import { Button, Dialog, DialogActions, ListMessage, ResultItem, ResultList, SearchInput, Section } from '../../../components/ui'
import { type TextBlockLanguage, type TextBlockOption, textBlockLanguages, textBlockOptionsQueryKey, textBlocksApi } from '../../document/textblocks/textBlocksApi'

// «Textblock einfügen» (Original: Editor mit Textblock-Baum, «Editor öffnen»): wählt einen
// Textblock in der Sprache der Offerte und hängt seinen formatierten Text an das Feld an.
// Das Einfügen an der Schreibmarke folgt mit der Vorarbeit V-10 (Entwurf Offerte 6.3).

interface Props {
  /** Sprache der Offerte; fehlt der Text darin, liefert der Server den deutschen. */
  language: string
  /** Bereich der Offerte: dessen Gruppen und die Gruppen ohne Bereich. */
  departmentId: string | null
  disabled: boolean
  /** Name des Felds für die Beschriftung, z. B. «Einleitung». */
  fieldName: string
  onPick: (richText: string) => void
}

const asLanguage = (value: string): TextBlockLanguage =>
  (textBlockLanguages as readonly string[]).includes(value) ? (value as TextBlockLanguage) : 'de'

export function TextBlockPicker(props: Props) {
  const [open, setOpen] = useState(false)
  return (
    <>
      <Button size="sm" icon="plus" disabled={props.disabled} onClick={() => setOpen(true)}>
        Textblock einfügen
      </Button>
      {open && (
        <TextBlockDialog
          language={asLanguage(props.language)}
          departmentId={props.departmentId}
          fieldName={props.fieldName}
          onClose={() => setOpen(false)}
          onPick={(text) => {
            props.onPick(text)
            setOpen(false)
          }}
        />
      )}
    </>
  )
}

function TextBlockDialog(props: {
  language: TextBlockLanguage
  departmentId: string | null
  fieldName: string
  onClose: () => void
  onPick: (richText: string) => void
}) {
  const params = useMemo(() => ({ departmentId: props.departmentId, language: props.language }), [props.departmentId, props.language])
  const { data, isLoading, error } = useQuery({ queryKey: textBlockOptionsQueryKey(params), queryFn: () => textBlocksApi.options(params) })
  const [filter, setFilter] = useState('')
  const [chosen, setChosen] = useState<TextBlockOption | null>(null)

  const groups = useMemo(() => {
    const needle = filter.trim().toLocaleLowerCase('de-CH')
    return (data ?? [])
      .map((group) => ({
        ...group,
        blocks: group.blocks.filter(
          (block) => needle === '' || `${group.name} ${block.title} ${block.textPlain}`.toLocaleLowerCase('de-CH').includes(needle),
        ),
      }))
      .filter((group) => group.blocks.length > 0)
  }, [data, filter])

  return (
    <Dialog title={`Textblock einfügen: ${props.fieldName}`} size="lg" onClose={props.onClose}>
      <div className="flex flex-col gap-3">
        <SearchInput
          type="search"
          aria-label="Textblöcke durchsuchen"
          placeholder="Suchen (Gruppe, Titel, Text)"
          value={filter}
          onChange={(event) => setFilter(event.target.value)}
        />
        <div className="grid max-h-[28rem] gap-4 overflow-y-auto md:grid-cols-2">
          <div className="min-w-0">
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {error && <ListMessage>{(error as Error).message}</ListMessage>}
            {!isLoading && !error && groups.length === 0 && <ListMessage>Kein Textblock gefunden.</ListMessage>}
            {groups.map((group) => (
              <Section key={group.id} title={group.name || '(ohne Namen)'} className="mb-3">
                <ResultList>
                  {group.blocks.map((block) => (
                    <ResultItem key={block.id} aria-current={chosen?.id === block.id ? 'true' : undefined} onClick={() => setChosen(block)} onDoubleClick={() => props.onPick(block.text)}>
                      {block.title || '(ohne Titel)'}
                    </ResultItem>
                  ))}
                </ResultList>
              </Section>
            ))}
          </div>
          <div className="min-w-0">
            {chosen === null ? (
              <p className="text-sm text-ink-subtle">Einen Textblock wählen; hier erscheint sein Text.</p>
            ) : (
              <Section title={chosen.title || '(ohne Titel)'}>
                <RichTextView value={chosen.text} />
              </Section>
            )}
          </div>
        </div>
        <DialogActions>
          <Button onClick={props.onClose}>Abbrechen</Button>
          <Button variant="primary" disabled={chosen === null} onClick={() => chosen !== null && props.onPick(chosen.text)}>
            Einfügen
          </Button>
        </DialogActions>
      </div>
    </Dialog>
  )
}
