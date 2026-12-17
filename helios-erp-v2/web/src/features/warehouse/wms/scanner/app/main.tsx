import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { ScannerApp } from './ScannerApp'
import '../../../../../index.css'

// Einstieg der Scanner-App (`web/scanner.html`; Entwurf «Scanner-App» 8.5): eigene Wurzel, gemeinsame Werte aus
// `index.css` und die API-Hilfe `lib/api.ts` wie am Arbeitsplatz.

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      // Listen ändern sich durch Scans; die Seiten laden selbst neu, wenn sie es brauchen.
      staleTime: 15_000,
      refetchOnWindowFocus: false,
      retry: false,
    },
  },
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <ScannerApp />
    </QueryClientProvider>
  </StrictMode>,
)
