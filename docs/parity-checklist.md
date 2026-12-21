# SoftForTorg — паритетність і релізи

## v5.7 (хвиля 53) — Period status · return reasons · supplier debt · WoW — done

### Periods / POS returns
- `GET /api/periods/status` — lockedToday / canPostToday / message
- `GET /api/pos/return-reasons` — стандартні причини
- Return API `reason` → comment `Повернення по № · причина`
- UI: чіпи причин у режимі повернення; banner на касі

### Reports / dashboard
- `GET /api/reports/supplier-payables` — борг постачальникам
- `GET /api/reports/sales-wow` — тиждень vs попередній
- Огляд: WoW, payables, статус періоду

### Quality
- e2e `ux-wave53.spec.mjs`, unit `Wave53Tests.cs`
- health **5.7.0-wave53**, wave **53**

## v5.6 (хвиля 52) — Stock-by-type · favorites · share receipt · ops snapshot — done

### Reports / ops
- `GET /api/reports/stock-by-type` — залишки за видами товарів
- `GET /api/ops/snapshot` — drafts / shifts / sales / offline / held
- UI: Звіти → **Склад/види**; Огляд → операції + види

### POS
- `GET/PUT /api/pos/favorites`, `POST .../toggle` — обране користувача
- `GET /api/print/receipt/{id}/share-text` — **Поділитись** (clipboard)

### Quality
- e2e `ux-wave52.spec.mjs`, unit `Wave52Tests.cs`
- health **5.6.0-wave52**, wave **52**

## v5.5 (хвиля 51) — Promos POS · dead stock · barcode check · offline stats — done

### POS / marketing
- `GET /api/pos/promos` — активні акції
- `POST /api/pos/promos/apply` — знижки на рядки кошика
- UI: чіпи акцій + «Краща»; **Обробити offline**

### Reports / catalog
- `GET /api/reports/dead-stock?days=` — залишок без продажів N днів
- `GET /api/products/barcode-check?code=` — унікальність штрихкоду
- `GET /api/offline/stats` — pending/failed

### Quality
- e2e `ux-wave51.spec.mjs`, unit `Wave51Tests.cs`
- health **5.5.0-wave51**, wave **51**

## v5.4 (хвиля 50) — Milestone · bulk print · Z-pack · margin — done

### Print / shift
- `POST /api/print/receipts/bulk` — до 20 чеків
- `GET /api/cash/shift/{id}/close-pack` — Z-текст (маржа, нотатка) → clipboard
- UI: **Друк обраних**, **Z-текст** на касі

### Margin
- `GET /api/reports/margin-today` — виручка/собів./маржа + top by profit
- `POST /api/pos/cart-margin` + client tip «Маржа ≈» на кошику
- Dashboard: блок **Маржа сьогодні**

### Quality
- e2e `ux-wave50.spec.mjs`, unit `Wave50Tests.cs`
- health **5.4.0-wave50**, wave **50**, ready wave=50

## v5.3 (хвиля 49) — Gift lookup · search+stock · shift note · top today — done

### POS / gift
- `GET /api/pos/gift-cert/{code}` — баланс / usable / message
- UI: **Перевірити** сертифікат → авто-сума списання

### Search / shift / dashboard
- `GET /api/search/rich` — товари з available + ціною (Ctrl+K)
- `GET/PUT /api/cash/shift/{id}/note` — нотатка передачі зміни (AppSettings)
- `GET /api/reports/top-products-today` — топ продажів на огляді

### Quality
- e2e `ux-wave49.spec.mjs`, unit `Wave49Tests.cs`
- health **5.3.0-wave49**, wave **49**

## v5.2 (хвиля 48) — Batch stock · held rename · quick partner · qty* — done

### POS / warehouse
- `POST /api/warehouse/stock/batch` — залишки для кошика без N+1
- `PATCH /api/pos/held/{id}` — перейменування відкладеного
- `POST /api/partners/quick` — швидкий клієнт з каси
- Qty `5*` — встановити к-сть останнього рядка
- `GET /api/warehouse/movements/export` CSV

### Quality
- e2e `ux-wave48.spec.mjs`, unit `Wave48Tests.cs`
- health **5.2.0-wave48**, wave **48**

## v5.1 (хвиля 47) — Live shift · cash move · doc clone · product history — done

### POS / cash
- `GET /api/cash/shift/{id}/live-summary` — чеки, сер. чек, expected cash, top products
- `POST /api/pos/cash-move` — видача / інкасація / внесення
- UI: блок «Зміна зараз» + форма касової операції

### Documents / products
- `POST /api/documents/{id}/clone` — чернетка-копія
- `GET /api/products/{id}/sales-history` + UI drawer «Історія» (ціни + продажі)

### Quality
- e2e `ux-wave47.spec.mjs`, unit `Wave47Tests.cs`
- health **5.1.0-wave47**, wave **47**

## v5.0 (хвиля 46) — Last sale · pin quick · low digest · docs CSV — done

### POS
- `GET /api/pos/last-sale` — останній чек зміни (передрук після refresh)
- Коментар до чека (`comment` на create sale)
- ★ pin у швидкі з рядка кошика → server quick-items
- Передрук: кнопка + **Ctrl+Shift+P**

### Warehouse / dashboard
- `GET /api/warehouse/low-stock/digest` — count + top N
- Dashboard strip «Низькі залишки»

### Documents
- `GET /api/documents/export` CSV (type/status/q)
- UI кнопка **CSV**

### Quality
- e2e `ux-wave46.spec.mjs`, unit `Wave46Tests.cs`
- health **5.0.0-wave46**, wave **46**

## v4.9 (хвиля 45) — Bulk cancel · scale scan · partner debt · audit filters — done

### Documents
- `POST /api/documents/bulk-cancel` — до 50, сторно/скасування
- UI: **Скасувати обрані**

### POS / barcode
- `GET /api/products/resolve-scan/{code}` — exact + ваговий EAN-13 (`2`+PLU+грами)
- `BarcodeUtil.TryParseScaleBarcode` / `BuildScaleBarcode`
- Каса: qty з ваг; partner debt/bonus chip

### Partners / audit
- `GET /api/partners/{id}/balance` — receivable / payable / bonus
- Audit: entityType + from/to UI; export з тими ж фільтрами

### Quality
- e2e `ux-wave45.spec.mjs`, unit `Wave45Tests.cs`
- health **4.9.0-wave45**, wave **45**

## v4.8 (хвиля 44) — Doc search · day backup · overstock pay · station chip — done

### Documents
- `GET /api/documents/page?q=` — server search (номер, партнер, фіскал, коментар)
- UI: debounced server search (не client-only filter)
- Drawer: **Перегляд** → `GET /api/print/receipt/{id}` + PrintPreviewModal

### Backup / sequences
- `POST /api/backup/day` — day-YYYYMMDD prefix
- DayWizard: кнопка «Бекап зараз»
- `GET /api/sequences` — counters + next preview (без increment)

### POS
- Overstock warn у pay drawer + confirm перед оплатою
- Station chip (`sft_station_code`, click to edit)

### Quality
- e2e `ux-wave44.spec.mjs`, unit `Wave44Tests.cs`
- health **4.8.0-wave44**, wave **44**

## v4.7 (хвиля 43) — Cart stock · held clear · report presets · palette recent — done

### POS
- `GET /api/warehouse/stock/by-product/{id}` — залишки по складах
- Cart lines show available qty (red if over-stock)
- `DELETE /api/pos/held` clear all held
- Customer display toggle on POS header

### Reports / palette
- Period chips: сьогодні / 7 / 30 / рік
- Ctrl+K recent destinations (localStorage)

### Quality
- e2e `ux-wave43.spec.mjs`, unit `Wave43Tests.cs`
- health **4.7.0-wave43**, wave **43**

## v4.6 (хвиля 42) — Hours report · search boost · dash actions · Z UI — done

### Reports
- `GET /api/reports/sales-by-hour` (24 buckets)
- Reports UI tab **По годинах** + chart

### Search / partners
- Command search: exact barcode/article first
- `GET /api/partners/{id}` + `/partners?id=` highlight

### Dashboard / POS
- Quick action chips (каса, Z, LOW, drafts, inbox, hours…)
- Z/X report card UI (not raw JSON only)
- `GET /api/cash/shifts/open`

### Quality
- e2e `ux-wave42.spec.mjs`, unit `Wave42Tests.cs`
- health **4.6.0-wave42**, wave **42**

## v4.5 (хвиля 41) — Palette v2 · day checklist · partners export · close confirm — done

### Command palette
- Expanded actions: close Z, return mode, labels, low stock, compare, drafts, inbox, mobile inv…
- Search hits deep-link `/products?id=` `/documents?id=` `/partners?id=`

### Day wizard / shift close
- `GET /api/ops/day-checklist` — sales/cash/card/drafts/fiscal/open shifts
- DayWizard summary cards + «потрібно закрити» banner
- POS `?close=1` → confirm dialog before Z; `?mode=return`

### Partners
- `GET /api/partners/export-all` + UI **Excel (усі)**

### Quality
- e2e `ux-wave41.spec.mjs`, unit `Wave41Tests.cs`
- health **4.5.0-wave41**, wave **41**

## v4.4 (хвиля 40) — Inbox · document drawer · labels UX · inv auto-flush — done

### Notifications inbox
- `GET /api/notifications/page`, `DELETE /api/notifications/{id}`, `POST /api/notifications/refresh`
- UI `/inbox` (nav Система → Сповіщення)

### Document drawer
- `GET /api/documents/{id}/summary`
- Documents: click number → side drawer (lines, print, post)

### Labels
- `POST /api/print/labels/preview`, copies 1–20 on print/ZPL
- ZPL `downloadOnly` → file download
- Products: copies input, preview, ZPL файл

### Mobile inventory
- Auto-flush `sft_inv_queue` on `online`
- Flush keeps failed items in queue
- `GET /api/inventory/offline-queue-stats`

### Quality
- e2e `ux-wave40.spec.mjs`, unit `Wave40Tests.cs`
- health **4.4.0-wave40**, wave **40**

## v4.3 (хвиля 39) — Daily polish · imports · deeplinks · ops attention — done

### Imports
- Partners XLSX/CSV `POST /api/import-export/partners.xlsx` + `partners-rows`
- Price list `POST /api/import-export/price-list` (barcode/article + retail)

### Catalog / POS
- `POST /api/products/{id}/duplicate`
- `GET /api/pos/recent-sales` + chips у режимі повернення
- Deep-link `/products?id=`, `/documents?status=0&id=`

### Ops
- `GET /api/ops/attention` — drafts, failed fiscal, low, shifts
- Dashboard attention: чернетки + помилки фіскалізації
- Stock compare → Excel
- ReportsPage hooks order fix (rules-of-hooks)

### Quality
- GitHub Actions `.github/workflows/ci.yml`
- e2e `ux-wave39.spec.mjs`, unit `Wave39Tests.cs`
- health **4.3.0-wave39**, wave **39**

## v4.2 (хвилі 34–38) — Store Ops · POS 3.0 · Multi-store · Admin · QA — done

Деталі: `docs/ux-roadmap-wave34-plus.md`. Schema **v23**, health **4.2.0-wave38**, wave **38**.

### 34 Store Ops
- XLSX/CSV import products (`/api/import-export/products.xlsx`, `products-rows`) dry-run + apply
- Supplier order from LOW (`POST /api/supplier-orders/from-low-stock`)
- Documents bulk post (`POST /api/documents/bulk-post`)
- UI: Products import, Warehouse LOW order, Documents bulk

### 35 POS 3.0
- Sale lookup `GET /api/pos/sale-lookup`
- Return-by-receipt UI + partial lines
- Line discount on cart
- Customer display live (agent)
- Server quick items `GET/PUT /api/pos/quick-items`

### 36 Multi-store
- Stock compare matrix `GET /api/warehouse/stock/compare`
- Transfer request draft `POST /api/warehouse/transfer-request`
- Warehouse tab Порівняння

### 37 Security Admin
- `Users.LastLoginAt`, revoke sessions API + UI
- Role templates + password policy API
- Audit entity deep-links

### 38 Quality
- `deploy/windows/ci.ps1`, unit `Wave34to38Tests`, e2e `ux-wave34-38.spec.mjs`
- Features: `xlsx-import`, `supplier-from-low`, `pos-return-by-receipt`, `stock-compare`, `session-revoke-ui`, `ci-quality`, …

## v3.7 (хвиля 33) — WebAuthn + full catalog XLSX + Audit UI — done

### WebAuthn / Passkeys
- Package **Fido2** 3.0.1, entity `WebAuthnCredentials` (schema **v22**)
- `GET/POST/DELETE /api/webauthn/*` register + login
- Settings → Passkey register/list/delete
- Login → «Увійти з Passkey»
- Origins: localhost:5173 / :5080 + `WebAuthn:*` config

### Full catalog XLSX
- `GET /api/products/export-all?q&max` (cap 50k)
- Products UI: **Excel (усі)**

### Audit UI
- `GET /api/audit/page` + improved `export`
- Page `/audit` (nav Система), DataTable + filters

### Tests / version
- e2e `ux-wave33.spec.mjs`
- health **3.7.0-wave33**, wave **33**

## v3.6 (хвиля 32) — recovery codes + XLSX lists — done

### 2FA recovery
- Schema **v21**: `Users.TotpRecoveryHashesJson` (BCrypt hashes)
- On enable 2FA → 8 one-time codes `xxxx-xxxx` shown once
- Login accepts recovery code as second factor
- `POST /api/auth/2fa/recovery-codes` regenerate
- Status: `recoveryCodesRemaining`

### XLSX lists
- Products toolbar **Excel** (current page)
- Warehouse stock **Excel**

### Tests / version
- e2e `ux-wave32.spec.mjs`, unit `Wave32Tests.cs`
- health **3.6.0-wave32**, wave **32**

## v3.5 (хвиля 31) — XLSX + TOTP 2FA — done

### Excel
- `web/src/lib/exportExcel.ts` — real **.xlsx** (minimal OOXML ZIP) + SpreadsheetML helper
- Reports → Excel downloads `.xlsx`

### 2FA TOTP
- Schema **v20**: `Users.TotpEnabled`, `Users.TotpSecret` (SecretProtector)
- `TotpService` RFC 6238
- Login: password ok + 2FA on → `{ requiresTwoFactor: true }`; then `totpCode`
- API: `POST /api/auth/2fa/setup|enable|disable`, `GET /api/auth/2fa/status`
- Settings → Система: setup / enable / disable UI
- LoginPage second step for 6-digit code

### Tests / version
- e2e `ux-wave31.spec.mjs`, unit `Wave31Tests.cs`
- health **3.5.0-wave31**, wave **31**

## v3.4 (хвиля 30) — multi-store + telemetry server — done

### Partners page
- `GET /api/partners/page?q&kind&skip&take` → envelope
- Partners UI server pager

### Multi-store compare
- `GET /api/reports/sales-by-store?from&to`
- Dashboard: `salesByStore`, `salesYesterdaySum`, `salesDeltaPercent`
- UI table «Порівняння точок / складів»

### Telemetry ingest
- `POST /api/telemetry/events` → JSONL under `%ProgramData%\SoftForTorg\telemetry\`
- `GET /api/telemetry/summary`
- Client: `flushTelemetryToServer`, server toggle, Admin flush/summary

### Tests / version
- e2e `ux-wave30.spec.mjs`, unit `Wave30Tests.cs`
- health **3.4.0-wave30**, wave **30**

## v3.3 (хвиля 29) — ops polish — done

### Product undo
- Archive toast **Undo** → `POST /api/products/{id}/restore`

### Brand on print
- `PrintService` uses `brand.name` AppSetting when set
- Brand PUT syncs `Company.Name`

### Documents
- `GET /api/documents/page?type&status&skip&take`
- UI: server pager, chips Чернетки/Проведені, **Провести** draft
- DocumentWizard: button **Чернетка** (`postImmediately: false`)

### Soft-lock PIN
- Settings → Система: PIN 4–8, lock now
- Idle timeout → soft-lock if PIN set
- POS 🔒 button · `SoftLockHost` overlay

### Excel export
- Reports → **Excel** (HTML-as-.xls, no lib)

### Tests
- `tests/.../Wave29Tests.cs`, `e2e/ux-wave29.spec.mjs`
- health **3.3.0-wave29**, wave **29**

## v3.2 (хвилі 26–28) — done

### 26 Workflow & Attention OS
- `AttentionList` + dismiss (per day), deep links
- DayWizard 2.0: API auto-marks (shift/sales/close), daily storage
- KPI deeplinks: `/reports?tab=days`, `/warehouse?low=1`
- Products **saved views**
- Toast **Undo** action (`useToast.undo`)

### 27 A11y
- `trapFocus` on ShortcutsHelp + CommandPalette
- Contextual F1 (path-aware groups)
- Font scale 100/112/125%, high contrast (`data-contrast`)
- Skip link «До змісту»
- POS `aria-live` region

### 28 Telemetry
- `lib/telemetry` ring buffer (500), opt-out
- Admin → **Використання**: top events, pay funnel, export/clear
- track: pay, palette, day wizard, attention, products views

### Version
- health **3.2.0-wave28**, wave **28**
- e2e `ux-wave26-28.spec.mjs`

## v3.1 (хвилі 21–25) — done

### 21 UI Consistency
- `ErrorPanel`, `FilterBar`
- PageHeader / empty patterns: Partners, Documents, Warehouse, Products, Finance, Inventory, …

### 22 Data Scale
- `GET /api/products/page?skip&take&q&sort` → `{ items, total, skip, take }`
- `GET /api/warehouse/stock/page` (+ optional skip/take on stock)
- DataTable **serverTotal / serverPage / onServerPageChange**
- ProductsPage server pager
- **React.lazy** routes in `App.tsx` (Suspense + PageSkeleton)
- DocumentWizard product preload take 80

### 23 POS Next
- Mode chips Продаж / Повернення
- Quick items (F2 add → quick bar, localStorage)
- Pay drawer denominations (50…1000 + «Без решти»)
- Camera barcode (BarcodeDetector) + sounds mute
- Print preview / numpad (wave 20+)

### 24 Brand Server
- `GET/PUT /api/company/brand` (AppSettings keys brand.*)
- Public GET for login branding
- Settings → Бренд → «Зберегти на сервер»
- `useBrand.hydrateFromServer` / `saveToServer`

### 25 Mobile / PWA 2.0
- Mobile inventory shell: large scan, sticky post, offline banner, vibrate
- Bottom nav offline queue badge
- `sw.js` cache `softfortorg-shell-v3`

### Tests & version
- Playwright `e2e/ux-wave21-25.spec.mjs`
- health **3.1.0-wave25**, wave **25**, schema **v19**
- features: `products-page-api`, `brand-server`, `pos-quick-items`, …

## v3.0 (хвиля 20) — UX P0–P2 — done

### Design system
- **tokens.css**: semantic colors, surfaces, accent, spacing scale, brand accent override
- **PageHeader**, **EmptyState**, **StatCard**, **Combobox**, SVG **Icons** (no emoji)
- **money / tabular-nums** globally

### POS
- Sticky pay panel, **btn-xl** pay buttons, **payment drawer** (cash change / mixed)
- Cart lines with qty steppers, held tabs, offline banner, optional numpad
- **PrintPreviewModal** for receipt

### Navigation
- Workspace switcher: Каса / Склад / Офіс / Система / Усе
- Icon rail collapse, brand mark/logo, **MobileBottomNav**, **CoachMarks**
- Command palette: **actions** + search

### Data & documents
- DataTable: pagination, sticky header, freeze first col, bulk bar, **column resize + reorder**
- DocumentWizard: Combobox product/partner/warehouse, **draft autosave**, sticky footer, Ctrl+Z undo line

### Dashboard / reports / brand
- Clickable KPI + attention list + sparklines
- Lightweight **SimpleBarChart / SimpleLineChart**
- Settings → **Бренд** (name, mark, accent, logo) white-label local

### Tests & health
- Playwright `e2e/ux-wave20.spec.mjs`; login-pos pay drawer flow
- health **3.0.0-wave20**, wave **20**, features `ux-*`

## v2.9 (хвиля 19) — done

### Inline products + live stock + e2e
- **PATCH `/api/products/{id}`** partial update for grid inline edit (name, article, barcode, unit, prices, type)
- **Products UI**: `InlineEditCell` — click cell → edit → Enter save / Esc cancel; live `productChanged` refresh
- **SignalR live-stock**: `stockChanged` after document post/storno; groups `wh:{id}` + `stock:all`; `productChanged` event
- **Client hub** `@microsoft/signalr` — auto connect with JWT, hub pill in shell, warehouse live banner
- **Vite** proxy `/hubs` (WebSocket)
- **Playwright**: `e2e/login-pos.spec.mjs` (login, POS scan/pay, inline edit, hub), updated `cashier.spec.mjs`
- health **2.9.0-wave19**, features: `inline-product-edit`, `live-stock`, `e2e-login-pos`

### Wave 19+ warehouse limits + wizards
- **Stock API** returns `minQty` / `maxQty` / `isLowStock`
- **PATCH `/api/stock-limits`** inline min/max per product+warehouse
- **Warehouse UI**: columns Мін./Макс. inline, LOW badge, filter, tab «Низькі»
- **DocumentWizard**: target warehouse, wholesale price, scan, test ids
- **Transfers** / **Invoices** rebuilt on wizard UX
- **E2E** `e2e/receipt-transfer.spec.mjs` (receipt stock delta, UI submit, transfer, invoice, min limits)


## v2.8 (хвиля 18) — done

### Security + UX hardening
- JWT production guard, CORS, CSP headers, login rate-limit
- Self-service password + token version revoke
- SecretProtector AES-GCM for PRRO/integrations
- Onboarding wizard, route guards, mobile nav, toast store
- Schema **v18** (`MustChangePassword`, `TokenVersion`, `OnboardingCompleted`)

## v2.7 (хвиля 19) — pilot fiscal — done

### Wave 19 Pilot fiscal & smoke
- **BlockSaleOnFiscalFail** (PrroSettings, default true): Live fiscal fail → post **rollback**
- Checkbox sell/return errors via **MapFriendlyError**
- Print receipt: clear **message** + POS **«Повторити друк»**
- Settings: toggle block-on-fiscal-fail
- `docs/pilot-checklist-ua.md`

## v2.6 (хвиля 18) — shop-ready polish — done

### Wave 18 Shop-ready polish
- **Role-filtered nav** (cashier minimal; merch/owner groups; «Усі модулі»)
- **День магазину** wizard on dashboard
- POS: **error beep**, humanized messages, **fiscal chip** (Mock/Live/off)
- **DataTable** on Products (sort, sticky header, column picker, CSV)
- Checkbox **friendly UA errors** (`MapFriendlyError`)

## v2.5 (хвиля 17) — done

### Wave 17 Integrations depth + inventory
- **Nova Poshta live TTN** (`InternetDocument/save`) when mock off + API key
- NP cities/warehouses lookup, live tracking
- **Inventory variance** report (`BookQuantity`), recount draft/post, CSV
- **Prom import polish**: live list when key set, product match, partner by phone, bulk import, status filter
- Schema **v17**, health **2.5.0-wave17**

## v2.4 (хвилі 15–16) — done

### Wave 15 Daily UX
- POS **full-screen** (body.pos-fullscreen)
- **Role home**: cashier → /pos
- **Server held receipts** `/api/pos/held`
- Products **CSV export** filtered
- Actionable notifications (agent offline, many shifts)

### Wave 16 Finance & network
- **Cash book** `/api/finance/cashbook`
- **Settlements** `/api/finance/settlements`
- **Distribute** multi-transfer `/api/warehouse/distribute`
- **RequiresSerial** + SerialsJson on sale lines
- Schema **v16**, health **2.4.0-wave16**

## v2.2 (хвиля 14) — Production hardening — done

- Negative stock **blocked** (`Stock:AllowNegative=false`) + clear product name in errors
- Weighted average cost on receipt
- **Pre-upgrade backup** + restore **verify** + pre-restore safety snapshot
- Checkbox **shift status / open / close**
- Agent **Windows raw printer** (`Agent:WindowsPrinterName`)
- Tests: no-stock sale throws; avg cost; Playwright day shell
- health **2.2.0-wave14**, schema **v14**

## v2.1 (хвиля 13) — done

- **МЕДОК ZIP** export ПН (Ф1/Ф2) + stock-form toggle
- **Cashier stations** registry + heartbeat
- **ZPL labels** (`/api/print/labels/zpl` → agent spool)
- Schema **v13**, health **2.1.0-wave13**, Agent **1.1.0**

## v2.0 (хвилі 0–12) — done

Повний шлях від фундаменту до production release package.

### v1.5–v1.6 / хвиля 10
- Update check (`/api/system/updates`, optional manifest)
- Multi-store catalog/stock JSON export-import
- Tray status API (`/api/system/tray-status`)
- Release notes endpoint

### v1.7 / хвиля 11
- Integrity scan (negative stock, dup barcodes, orphans)
- Soft-delete products (archive/restore)
- Sales by cashier report

### v2.0 / хвиля 12
- Full diagnostics + SQLite VACUUM
- About + Admin UI (`/admin`)
- `package-release.ps1`
- Schema meta **v12**, health **2.0.0-wave12**, Agent **1.0.0**

---

## Earlier waves (summary)

| Wave | Version | Highlights |
|------|---------|------------|
| 0–1 | — | Auth, POS, documents, stock ledger |
| 2 | — | Network, invoices, marketing, PRRO mock, offline |
| 3 | — | Locations, SN, repair, production, integrations |
| 4 | — | Periods, templates, PWA inventory, themes |
| 5 | 1.1 | Storno, RBAC UI, hybrid offline, Docker PG, tests |
| 6 | 1.2 | SignalR, bulk reprice, EAN-13, partner balances |
| 7 | 1.3 | Price history, auto-backup, supplier orders |
| 8 | 1.4 | Non-destructive schema, Checkbox live, COM, Playwright |
| 9 | 1.5 | Checkbox sign-in, CAS/DIGI scales, Windows services |

## later (keys / hardware / legal)
- Live Checkbox production credentials & fiscal shift rules per DPA
- Vendor-specific scale firmware edge cases
- МЕДОК/АртЗвіт tax filing
- Full EF Core migration history (optional; schema upgrade covers ADD)
