import { RouterProvider } from '@tanstack/react-router'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'

import { router } from './routes.ts'
import { SessionGate } from './session/SessionGate.tsx'
import { applyTheme, storedTheme } from './shell/theme.ts'

// Load once, at the root, in this order.
import '@fonoteca/tokens/tokens.css'
import '@fonoteca/ui-next/design.css'
import '@fonoteca/ui-next/reset.css'
import './app.css'

const container = document.getElementById('root')
if (!container) throw new Error('#root is missing from index.html')

applyTheme(storedTheme())

createRoot(container).render(
  <StrictMode>
    <SessionGate>
      <RouterProvider router={router} />
    </SessionGate>
  </StrictMode>,
)
