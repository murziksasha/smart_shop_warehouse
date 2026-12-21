import { lazy, Suspense, useEffect, type ReactNode } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { AppLayout } from './components/AppLayout'
import { ErrorBoundary } from './components/ErrorBoundary'
import { PageSkeleton } from './components/Skeleton'
import { useAuth } from './store/auth'
import { LoginPage } from './pages/LoginPage'
import { DashboardPage } from './pages/DashboardPage'

// Wave 22: lazy routes — smaller initial bundle for cashier path
const PosPage = lazy(() => import('./pages/PosPage').then((m) => ({ default: m.PosPage })))
const ProductsPage = lazy(() => import('./pages/ProductsPage').then((m) => ({ default: m.ProductsPage })))
const WarehousePage = lazy(() => import('./pages/WarehousePage').then((m) => ({ default: m.WarehousePage })))
const ReceiptsPage = lazy(() => import('./pages/ReceiptsPage').then((m) => ({ default: m.ReceiptsPage })))
const PartnersPage = lazy(() => import('./pages/PartnersPage').then((m) => ({ default: m.PartnersPage })))
const DocumentsPage = lazy(() => import('./pages/DocumentsPage').then((m) => ({ default: m.DocumentsPage })))
const SettingsPage = lazy(() => import('./pages/SettingsPage').then((m) => ({ default: m.SettingsPage })))
const ReturnsPage = lazy(() => import('./pages/ReturnsPage').then((m) => ({ default: m.ReturnsPage })))
const WriteOffsPage = lazy(() => import('./pages/WriteOffsPage').then((m) => ({ default: m.WriteOffsPage })))
const InventoryPage = lazy(() => import('./pages/InventoryPage').then((m) => ({ default: m.InventoryPage })))
const RevaluationPage = lazy(() => import('./pages/RevaluationPage').then((m) => ({ default: m.RevaluationPage })))
const ReportsPage = lazy(() => import('./pages/ReportsPage').then((m) => ({ default: m.ReportsPage })))
const NetworkPage = lazy(() => import('./pages/NetworkPage').then((m) => ({ default: m.NetworkPage })))
const TransfersPage = lazy(() => import('./pages/TransfersPage').then((m) => ({ default: m.TransfersPage })))
const InvoicesPage = lazy(() => import('./pages/InvoicesPage').then((m) => ({ default: m.InvoicesPage })))
const AssemblyPage = lazy(() => import('./pages/AssemblyPage').then((m) => ({ default: m.AssemblyPage })))
const MarketingPage = lazy(() => import('./pages/MarketingPage').then((m) => ({ default: m.MarketingPage })))
const CrmPage = lazy(() => import('./pages/CrmPage').then((m) => ({ default: m.CrmPage })))
const SupplierOrdersPage = lazy(() =>
  import('./pages/SupplierOrdersPage').then((m) => ({ default: m.SupplierOrdersPage })),
)
const AdminToolsPage = lazy(() => import('./pages/AdminToolsPage').then((m) => ({ default: m.AdminToolsPage })))
const FinancePage = lazy(() => import('./pages/FinancePage').then((m) => ({ default: m.FinancePage })))
const AuditPage = lazy(() => import('./pages/AuditPage').then((m) => ({ default: m.AuditPage })))
const InboxPage = lazy(() => import('./pages/InboxPage').then((m) => ({ default: m.InboxPage })))

const LocationsPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.LocationsPage })))
const SerialsPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.SerialsPage })))
const RepairsPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.RepairsPage })))
const ProductionPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.ProductionPage })))
const ShippingPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.ShippingPage })))
const MarketplacePage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.MarketplacePage })))
const MessagingPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.MessagingPage })))
const BankPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.BankPage })))
const PayrollPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.PayrollPage })))
const StockLimitsPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.StockLimitsPage })))
const TaxPage = lazy(() => import('./pages/Wave3Pages').then((m) => ({ default: m.TaxPage })))
const MobileInventoryPage = lazy(() =>
  import('./pages/Wave3Pages').then((m) => ({ default: m.MobileInventoryPage })),
)

const PeriodsPage = lazy(() => import('./pages/Wave4Pages').then((m) => ({ default: m.PeriodsPage })))
const TemplatesPage = lazy(() => import('./pages/Wave4Pages').then((m) => ({ default: m.TemplatesPage })))
const StoreOrdersPage = lazy(() => import('./pages/Wave4Pages').then((m) => ({ default: m.StoreOrdersPage })))
const CompanyPage = lazy(() => import('./pages/Wave4Pages').then((m) => ({ default: m.CompanyPage })))
const ExtendedReportsPage = lazy(() =>
  import('./pages/Wave4Pages').then((m) => ({ default: m.ExtendedReportsPage })),
)

function Protected({ children }: { children: ReactNode }) {
  const { user, loading, loadMe } = useAuth()

  useEffect(() => {
    loadMe()
  }, [loadMe])

  if (loading) {
    return (
      <div className="app-loading" role="status" aria-live="polite">
        <div className="app-loading-spinner" />
        <span className="muted">Завантаження…</span>
      </div>
    )
  }

  if (!user) return <Navigate to="/login" replace />
  return children
}

function RequirePerm({
  perm,
  children,
}: {
  perm?: string | string[]
  children: ReactNode
}) {
  const { hasPermission } = useAuth()
  if (perm && !hasPermission(perm)) {
    return (
      <div className="card forbidden-card" data-testid="forbidden">
        <h1 className="page-title">Немає доступу</h1>
        <p className="page-sub">У вашої ролі немає прав для цього розділу.</p>
        <a className="btn btn-primary" href="/">
          На огляд
        </a>
      </div>
    )
  }
  return children
}

function R({ perm, el }: { perm?: string | string[]; el: ReactNode }) {
  return (
    <ErrorBoundary>
      <RequirePerm perm={perm}>
        <Suspense fallback={<PageSkeleton rows={5} />}>{el}</Suspense>
      </RequirePerm>
    </ErrorBoundary>
  )
}

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route
        path="/"
        element={
          <Protected>
            <AppLayout />
          </Protected>
        }
      >
        <Route index element={<DashboardPage />} />
        <Route path="pos" element={<R perm="pos.use" el={<PosPage />} />} />
        <Route path="products" element={<R perm="products.view" el={<ProductsPage />} />} />
        <Route path="receipts" element={<R perm="documents.post" el={<ReceiptsPage />} />} />
        <Route path="transfers" element={<R perm="documents.post" el={<TransfersPage />} />} />
        <Route path="store-orders" element={<R perm="documents.post" el={<StoreOrdersPage />} />} />
        <Route path="supplier-orders" element={<R perm="documents.post" el={<SupplierOrdersPage />} />} />
        <Route path="invoices" element={<R perm="documents.post" el={<InvoicesPage />} />} />
        <Route path="assembly" element={<R perm="documents.post" el={<AssemblyPage />} />} />
        <Route path="returns" element={<R perm={['pos.use', 'documents.post']} el={<ReturnsPage />} />} />
        <Route path="writeoffs" element={<R perm="documents.post" el={<WriteOffsPage />} />} />
        <Route path="inventory" element={<R perm="documents.post" el={<InventoryPage />} />} />
        <Route path="revaluation" element={<R perm="documents.post" el={<RevaluationPage />} />} />
        <Route path="warehouse" element={<R perm="warehouse.view" el={<WarehousePage />} />} />
        <Route path="network" element={<R perm="network.manage" el={<NetworkPage />} />} />
        <Route path="partners" element={<R perm="partners.view" el={<PartnersPage />} />} />
        <Route path="crm" element={<R perm="partners.view" el={<CrmPage />} />} />
        <Route path="marketing" element={<R perm="partners.edit" el={<MarketingPage />} />} />
        <Route path="locations" element={<R perm="warehouse.view" el={<LocationsPage />} />} />
        <Route path="serials" element={<R perm={['products.view', 'products.edit']} el={<SerialsPage />} />} />
        <Route path="repairs" element={<R perm="service.manage" el={<RepairsPage />} />} />
        <Route path="production" element={<R perm="production.manage" el={<ProductionPage />} />} />
        <Route path="shipping" element={<R perm="integrations.manage" el={<ShippingPage />} />} />
        <Route path="marketplace" element={<R perm="integrations.manage" el={<MarketplacePage />} />} />
        <Route path="messaging" element={<R perm="partners.edit" el={<MessagingPage />} />} />
        <Route path="bank" element={<R perm="finance.view" el={<BankPage />} />} />
        <Route path="payroll" element={<R perm="payroll.manage" el={<PayrollPage />} />} />
        <Route path="stock-limits" element={<R perm="warehouse.view" el={<StockLimitsPage />} />} />
        <Route path="tax" element={<R perm="finance.edit" el={<TaxPage />} />} />
        <Route path="mobile/inventory" element={<R perm="documents.post" el={<MobileInventoryPage />} />} />
        <Route path="periods" element={<R perm="settings.manage" el={<PeriodsPage />} />} />
        <Route path="templates" element={<R perm="settings.manage" el={<TemplatesPage />} />} />
        <Route path="company" element={<R perm="settings.manage" el={<CompanyPage />} />} />
        <Route path="reports-ext" element={<R perm="reports.view" el={<ExtendedReportsPage />} />} />
        <Route path="documents" element={<R perm="documents.view" el={<DocumentsPage />} />} />
        <Route path="reports" element={<R perm="reports.view" el={<ReportsPage />} />} />
        <Route path="settings" element={<R perm={['settings.manage', 'users.manage', 'backup.manage', 'integrations.manage']} el={<SettingsPage />} />} />
        <Route path="admin" element={<R perm="settings.manage" el={<AdminToolsPage />} />} />
        <Route path="finance" element={<R perm="finance.view" el={<FinancePage />} />} />
        <Route path="audit" element={<R perm={['settings.manage', 'users.manage']} el={<AuditPage />} />} />
        <Route path="inbox" element={<R el={<InboxPage />} />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
