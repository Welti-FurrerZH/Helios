import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Die Oberfläche spricht die API immer unter /api an. In der Entwicklung leitet
// Vite diese Aufrufe an die lokal laufende API weiter.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': 'http://localhost:5143',
    },
  },
})
