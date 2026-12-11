import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Where the server listens; set when it runs elsewhere than its default port.
const serverOrigin = process.env.FONOTECA_SERVER ?? 'http://localhost:5088'

export default defineConfig({
  plugins: [react()],
  server: {
    host: true,
    allowedHosts: ['.dev.internal'],
    port: 5174,
    strictPort: true,
    // The server on this app's own origin, so the session cookie is first-party.
    proxy: { '/api': serverOrigin, '/openapi': serverOrigin },
  },
  build: { sourcemap: true },
})
