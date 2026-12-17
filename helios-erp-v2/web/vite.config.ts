import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Die Oberfläche spricht die API immer unter /api an. In der Entwicklung leitet
// Vite diese Aufrufe an die lokal laufende API weiter.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  // Zweiter Einstieg: die App der Handscanner (WMS-Welle W6, S6); ausliefern mit Cache-Control: no-cache, nur über HTTPS.
  build: { rollupOptions: { input: { main: 'index.html', scanner: 'scanner.html' } } },
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': 'http://localhost:5143',
    },
  },
})
