import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [react()],
  server: {
    host: true,
    allowedHosts: ['.dev.internal'],
    port: 5174,
    strictPort: true,
    // The server on this app's own origin, so the session cookie is first-party.
    proxy: { '/api': 'http://localhost:5088', '/openapi': 'http://localhost:5088' },
  },
  build: { sourcemap: true },
})
