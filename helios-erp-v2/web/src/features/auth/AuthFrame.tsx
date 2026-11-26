import { type ReactNode, useId } from 'react'
import { AppBar, Card, ProductName } from '../../components/ui'

/** Seitenrahmen für Anmeldung und erzwungene Passwortänderung: Kopfleiste und eine ruhige, mittige Karte. */
export function AuthFrame({ title, children }: { title: string; children: ReactNode }) {
  const titleId = useId()
  return (
    <div className="flex h-full flex-col bg-canvas">
      <AppBar>
        <ProductName />
      </AppBar>
      <main className="flex min-h-0 flex-1 items-start justify-center overflow-auto px-4 pb-8 pt-[12vh]">
        <Card as="section" aria-labelledby={titleId} className="w-full max-w-sm p-6">
          <h1 id={titleId} className="mb-5 text-lg font-semibold tracking-tight text-ink">
            {title}
          </h1>
          {children}
        </Card>
      </main>
    </div>
  )
}
