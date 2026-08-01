import { useEffect } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { AppLayout } from './components/AppLayout'
import { useAuth } from './store/auth'
import { LoginPage } from './pages/LoginPage'
import { DashboardPage } from './pages/DashboardPage'
import { ProductsPage } from './pages/ProductsPage'
import { WarehousePage } from './pages/WarehousePage'
import { ReceiptsPage } from './pages/ReceiptsPage'
import { PosPage } from './pages/PosPage'
import { PartnersPage } from './pages/PartnersPage'
import { DocumentsPage } from './pages/DocumentsPage'
import { SettingsPage } from './pages/SettingsPage'
import { ReturnsPage } from './pages/ReturnsPage'
import { WriteOffsPage } from './pages/WriteOffsPage'
import { InventoryPage } from './pages/InventoryPage'
import { RevaluationPage } from './pages/RevaluationPage'
import { ReportsPage } from './pages/ReportsPage'
import { NetworkPage } from './pages/NetworkPage'
import { TransfersPage } from './pages/TransfersPage'
import { InvoicesPage } from './pages/InvoicesPage'
import { AssemblyPage } from './pages/AssemblyPage'
import { MarketingPage } from './pages/MarketingPage'
import { CrmPage } from './pages/CrmPage'
import {
  LocationsPage,
  SerialsPage,
  RepairsPage,
  ProductionPage,
  ShippingPage,
  MarketplacePage,
  MessagingPage,
  BankPage,
  PayrollPage,
  StockLimitsPage,
  TaxPage,
  MobileInventoryPage,
} from './pages/Wave3Pages'
import {
  PeriodsPage,
  TemplatesPage,
  StoreOrdersPage,
  CompanyPage,
  ExtendedReportsPage,
} from './pages/Wave4Pages'
import { SupplierOrdersPage } from './pages/SupplierOrdersPage'
import { AdminToolsPage } from './pages/AdminToolsPage'
import { FinancePage } from './pages/FinancePage'

function Protected({ children }: { children: React.ReactNode }) {
  const { user, loading, loadMe } = useAuth()

  useEffect(() => {
    loadMe()
  }, [loadMe])

  if (loading) {
    return (
      <div style={{ display: 'grid', placeItems: 'center', height: '100%' }} className="muted">
        Завантаження…
      </div>
    )
  }

  if (!user) return <Navigate to="/login" replace />
  return children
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
        <Route path="pos" element={<PosPage />} />
        <Route path="products" element={<ProductsPage />} />
        <Route path="receipts" element={<ReceiptsPage />} />
        <Route path="transfers" element={<TransfersPage />} />
        <Route path="store-orders" element={<StoreOrdersPage />} />
        <Route path="supplier-orders" element={<SupplierOrdersPage />} />
        <Route path="invoices" element={<InvoicesPage />} />
        <Route path="assembly" element={<AssemblyPage />} />
        <Route path="returns" element={<ReturnsPage />} />
        <Route path="writeoffs" element={<WriteOffsPage />} />
        <Route path="inventory" element={<InventoryPage />} />
        <Route path="revaluation" element={<RevaluationPage />} />
        <Route path="warehouse" element={<WarehousePage />} />
        <Route path="network" element={<NetworkPage />} />
        <Route path="partners" element={<PartnersPage />} />
        <Route path="crm" element={<CrmPage />} />
        <Route path="marketing" element={<MarketingPage />} />
        <Route path="locations" element={<LocationsPage />} />
        <Route path="serials" element={<SerialsPage />} />
        <Route path="repairs" element={<RepairsPage />} />
        <Route path="production" element={<ProductionPage />} />
        <Route path="shipping" element={<ShippingPage />} />
        <Route path="marketplace" element={<MarketplacePage />} />
        <Route path="messaging" element={<MessagingPage />} />
        <Route path="bank" element={<BankPage />} />
        <Route path="payroll" element={<PayrollPage />} />
        <Route path="stock-limits" element={<StockLimitsPage />} />
        <Route path="tax" element={<TaxPage />} />
        <Route path="mobile/inventory" element={<MobileInventoryPage />} />
        <Route path="periods" element={<PeriodsPage />} />
        <Route path="templates" element={<TemplatesPage />} />
        <Route path="company" element={<CompanyPage />} />
        <Route path="reports-ext" element={<ExtendedReportsPage />} />
        <Route path="documents" element={<DocumentsPage />} />
        <Route path="reports" element={<ReportsPage />} />
        <Route path="settings" element={<SettingsPage />} />
        <Route path="admin" element={<AdminToolsPage />} />
        <Route path="finance" element={<FinancePage />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
