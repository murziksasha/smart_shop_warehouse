import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import App from './App'
import { ToastHost } from './components/ToastHost'
import { ConfirmDialogHost } from './components/ConfirmDialog'
import { SoftLockHost } from './components/SoftLock'
import { ErrorBoundary } from './components/ErrorBoundary'
import './index.css'
import { useBrand } from './store/brand'
import { scheduleTelemetryFlush } from './lib/telemetry'

useBrand.getState().hydrate()
void useBrand.getState().hydrateFromServer()
scheduleTelemetryFlush()

const queryClient = new QueryClient({
  defaultOptions: {
    queries: { retry: 1, refetchOnWindowFocus: false },
  },
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ErrorBoundary>
      <QueryClientProvider client={queryClient}>
        <BrowserRouter>
          <App />
          <ToastHost />
          <ConfirmDialogHost />
          <SoftLockHost />
        </BrowserRouter>
      </QueryClientProvider>
    </ErrorBoundary>
  </StrictMode>,
)
