# SoftForTorg — глибокий UX/product roadmap (після v3.0 / wave 20)

**Статус:** хвилі **21–28 реалізовані** у v3.2 (див. `parity-checklist.md`).  
**База:** v3.0–v3.2  
**Мета:** retail OS на всіх екранах, 10k+ SKU, каса/склад щодня.

---

## 0. Контекст і обмеження

### Що вже є (не переробляти з нуля)

| Шар | Стан |
|-----|------|
| Design tokens | `web/src/styles/tokens.css` + `index.css` |
| Shell | workspaces, icon rail, brand local, coach marks, mobile bottom nav |
| POS | fullscreen, pay drawer, steppers, held, offline queue, print preview |
| DataTable | client pager, bulk, sticky, freeze, resize/reorder |
| DocumentWizard | combobox, draft autosave, sticky footer |
| PWA | `sw.js` + manifest (переважно inventory) |
| API products | `GET /api/products?q&take` (default take=200, **без skip/total**) |

### Ключові розриви (gap analysis)

1. **Неконсистентність UI** — PageHeader/EmptyState лише на ~6 екранах; ~25+ pages ще «старий» заголовок.
2. **Немає server-side pagination** — `take=200/500` + client slice; на 5–50k SKU UI/API впадуть.
3. **Eager routes** — `App.tsx` імпортує всі pages статично → bundle ~600 KB gzip ~163 KB.
4. **Brand лише localStorage** — не синхронізується між ПК мережі.
5. **POS** — немає quick items, camera scan, уніфікованого return flow.
6. **Empty/Error/Loading** — різні патерни на різних сторінках.
7. **Dashboard KPI** — лінк на `/reports` без deep-filter query.
8. **Mobile inventory** — PWA є, але UX окремий від shell polish.
9. **E2E** — wave20 є; немає perf/a11y/regression suite на всі list pages.
10. **Аналітика використання** — відсутня (немає даних, *що* реально клікають).

### Принципи roadmap

- **Workflow > chrome** — каса/прихід/склад перші.
- **Один visual language** — не новий UI kit, розширення v3.
- **API-first для даних** — UI не «малює» 10k рядків у пам’яті.
- **Role-first** — cashier / merchandiser / owner бачать різне home.
- **Вимірюваність** — кожна хвиля: e2e + 2–3 UX-метрики успіху.
- **Без Material/Ant rewrite**.

### Цільові персони

| Персона | Пристрій | Топ-задачі/день | Біль зараз |
|---------|----------|-----------------|------------|
| Касир | Desktop + сканер / планшет | Зміна, скан, оплата, F-keys | Швидкість, великі кнопки, помилки «людською» мовою |
| Merchandiser | Laptop / tablet | Прихід, залишки, інвент, ціни | Великі таблиці, фільтри, offline scan |
| Owner/Admin | Desktop | Огляд, звіти, користувачі, бренд | KPI→дія, multi-store, white-label |
| Support (ви) | Dev | Діагностика | Telemetry, e2e, health features |

---

## 1. Огляд хвиль (high-level)

| Хвиля | Код | Назва | Тривалість* | Залежності |
|-------|-----|-------|-------------|------------|
| **21** | A | UI Consistency Sweep | 1–1.5 тиж | — |
| **22** | B | Data Scale (API + tables + lazy) | 1.5–2 тиж | 21 бажано |
| **23** | C | POS Next (quick/camera/return) | 1.5–2 тиж | 21; 22 для search API |
| **24** | D | Brand Server + Print identity | 1 тиж | 21 |
| **25** | E | Mobile/PWA Inventory 2.0 | 1–1.5 тиж | 22 (stock page API) |
| **26** | F | Workflow & Attention OS | 1–1.5 тиж | 21–22 |
| **27** | G | A11y + Density + Focus | 1 тиж | 21 |
| **28** | H | Insights & Product telemetry | 0.5–1 тиж | — (можна паралельно) |

\*Орієнтир 1 full-stack dev; можна паралелити 24∥25, 27∥28.

**MVP «продакшн-мережа»:** 21 + 22 + 23.  
**MVP «white-label мережа»:** +24.  
**MVP «склад у полі»:** +25.

---

## 2. Хвиля 21 — UI Consistency Sweep (A)

### Мета
Кожна сторінка виглядає як v3: PageHeader, EmptyState, ErrorPanel, toolbar pattern, money alignment.

### Scope

#### 2.1 Компоненти (нові/розширення)

| Компонент | Призначення |
|-----------|-------------|
| `ErrorPanel` | title, message, retry, optional details; `role="alert"` |
| `PageShell` | optional wrapper: header + error + children + sticky actions |
| `FilterBar` | search + chips + clear; storageKey для saved filters |
| `StatusBadge` | draft/posted/low/offline — єдина семантика |
| `LoadingBlock` | skeleton/page already exists → standardize export |

#### 2.2 Міграція сторінок (чеклист)

**Tier 1 (щодня):**  
`PartnersPage`, `WarehousePage`, `DocumentsPage`, `ReturnsPage`, `WriteOffsPage`, `InventoryPage`, `FinancePage`

**Tier 2 (операції):**  
`TransfersPage`/`ReceiptsPage`/`InvoicesPage` (вже wizard — лише header/empty history), `AssemblyPage`, `SupplierOrdersPage`, `RevaluationPage`

**Tier 3 (рідше):**  
`NetworkPage`, `CrmPage`, `MarketingPage`, `AdminToolsPage`, усі `Wave3Pages` / `Wave4Pages` exports

**Правило міграції (копіпаста-патерн):**
```
PageHeader(title, subtitle, breadcrumbs, actions)
error → ErrorPanel + retry
loading → PageSkeleton
empty table → EmptyState + CTA
суми → className="money" / DataColumn.numeric
```

#### 2.3 Forbidden / Login polish
- `RequirePerm` → EmptyState + link home (не raw card)
- Login: brand already; додати `ErrorPanel` style consistency

#### 2.4 Definition of Done (DoD)
- [ ] 100% routes під AppLayout мають PageHeader **або** fullscreen POS exception
- [ ] Немає «сирих» `.empty` без CTA на Tier 1
- [ ] `npm run build` OK
- [ ] e2e smoke: partners, warehouse, documents load headers (`data-testid="page-header"`)
- [ ] docs: user-guide короткий абзац «єдиний UI»

#### 2.5 Out of scope 21
Нові API, POS features, brand server.

#### 2.6 Ризики
- Багато файлів → робити PR по Tier; не один monolit-diff.
- Wave3/4 pages — товсті файли; міняти лише header/empty, не бізнес-логіку.

---

## 3. Хвиля 22 — Data Scale (B)

### Мета
Каталог і склад працюють на 10k–50k SKU без зависань.

### 3.1 Backend API contract

#### Products
**Зараз:** `GET /api/products?q&take=200` → `List<ProductDto>`

**Новий (backward compatible):**
```
GET /api/products?q=&skip=0&take=50&sort=name&dir=asc&typeId=&includeArchived=false
Response:
{
  "items": [ ProductDto... ],
  "total": 12345,
  "skip": 0,
  "take": 50
}
```
- Старий клієнт: якщо не передає `skip` і Accept не вимагає envelope — можна повернути **або** list як зараз **або** завжди envelope з wave≥21 feature flag.
- **Рекомендація:** новий endpoint `GET /api/products/page` + old list лишається (take max cap 500).

#### Stock
```
GET /api/warehouse/stock?warehouseId=&q=&skip=&take=&lowOnly=true
{ items, total, skip, take }
```

#### Partners / Documents (фаза 22b)
Той самий envelope; documents уже мають take — додати skip+total.

#### Caps
- max `take` = 100 (list UI), 500 (export/combobox explicit)
- Combobox server search: `take=30`, debounce 200ms

### 3.2 Frontend

| Зміна | Деталі |
|-------|--------|
| `api/listPage.ts` | helper `fetchPage<T>(path, params)` |
| DataTable | mode `server`: `page`, `pageSize`, `total`, `onPageChange`, optional `onSortChange` |
| ProductsPage | server page + search; прибрати повний load |
| WarehousePage | server page + lowOnly chip |
| DocumentWizard | product combobox: async `onQueryChange` → API, не 500 preload |
| Virtualization (опційно 22c) | `@tanstack/react-virtual` лише якщо page size >100 visible; інакше server page достатньо |

### 3.3 Lazy routes

`App.tsx`:
```tsx
const PosPage = lazy(() => import('./pages/PosPage').then(m => ({ default: m.PosPage })))
// ...
<Suspense fallback={<PageSkeleton />}>
  <Routes>...</Routes>
</Suspense>
```
- **Eager:** Login, AppLayout shell, Dashboard (або lazy dashboard теж)
- **Lazy:** усе інше, особливо Wave3/4, Reports, Admin
- Ціль: initial JS **&lt; 250 KB gzip** для cashier path `/pos`

### 3.4 DoD
- [ ] Products list 10k mock/seed: TTI table &lt; 1s after search
- [ ] Network tab: products request take≤50
- [ ] Combobox wizard не вантажить 500 на mount (або take≤50)
- [ ] Lazy: separate chunks in `dist/assets`
- [ ] e2e: products search + page next; health feature `products-page-api`
- [ ] Backward compat: old `GET /api/products?take=20` still works

### 3.5 Ризики
- Breaking DTO shape → prefer new `/page` route
- Inline edit + server page: refresh only current page after PATCH
- SignalR productChanged: patch row in current page or invalidate query

### 3.6 Schema
Не обов’язково; індекси БД: `Products(Name)`, `Products(Barcode)`, `Products(Article)` якщо ще немає — перевірити EF/SQLite.

---

## 4. Хвиля 23 — POS Next (C)

### Мета
Каса швидша на touch і без сканера; повернення в тому ж UX.

### 4.1 Quick items (улюблені)

**UI:** сітка 2×4 / 3×4 під scan (або збоку на wide).  
**Data:** `localStorage sft_pos_quick` + optional server `GET/PUT /api/pos/quick-items?stationCode=`  
**Поведінка:** tap → add to cart; long-press → remove; edit mode from shift menu.

### 4.2 Camera barcode

- Feature detect `BarcodeDetector` (Chrome/Android); fallback message «підключіть сканер / введіть вручну»
- UI: кнопка «Камера» → fullscreen video overlay → on detect addProduct + beep
- Permissions UX: clear error if denied
- **Не** тягнути важкі lib якщо BarcodeDetector є; optional `@zxing/browser` як fallback (окремий lazy chunk)

### 4.3 Return flow (unified)

**Зараз:** «Повернення останнього» + окрема `/returns`.  
**Ціль:**
1. POS mode toggle: `Продаж | Повернення`
2. Return by receipt number / scan fiscal / last sale
3. Line select qty to return → confirm → API existing return endpoint
4. Same pay panel semantics (refund cash/card)

### 4.4 Cash denominations

- Chip row: 20 / 50 / 100 / 200 / 500 / 1000 ₴ → sets `payCashInput`
- Exact amount button «Без решти»

### 4.5 Audio / mute

- `sft_pos_sounds`: scan ok / error / pay ok
- Toggle in POS header; default on for cashier stations

### 4.6 Customer display (agent)

- Уже є fetch display — розширити: line name + total live on cart change (throttled 200ms)
- Settings: enable customer display

### 4.7 DoD
- [ ] Quick item add &lt; 2 taps
- [ ] Camera path e2e mock (inject barcode event) optional
- [ ] Return mode e2e API+UI smoke
- [ ] Denomination fills pay drawer
- [ ] feature flags: `pos-quick-items`, `pos-camera`, `pos-return-mode`
- [ ] F1 shortcuts updated

### 4.8 Out of scope 23
Full offline multi-doc sync; weighing UI redesign (keep F6).

---

## 5. Хвиля 24 — Brand Server + Print identity (D)

### Мета
White-label мережі: один бренд на всіх касах.

### 5.1 Data model

Schema bump (v19+ → next):
```
CompanyProfile or SystemSettings keys:
  brand.name
  brand.mark
  brand.accent  (#hex)
  brand.logoUrl or brand.logoBlob (store file under ProgramData)
```

### 5.2 API
```
GET  /api/company/brand   (AllowAnonymous or authenticated — login needs name/logo)
PUT  /api/company/brand   (settings.manage)
POST /api/company/brand/logo  multipart
```

### 5.3 Client
- `useBrand.hydrate()` → fetch server, fallback local
- Login page uses server brand before auth if public GET
- Settings → Бренд: save to server + optimistic local
- CSS `--brand-accent` as now

### 5.4 Print
- Receipt HTML/text template: shop name + logo line
- Label header optional
- `PrintController` inject brand from settings

### 5.5 DoD
- [ ] Two browsers: set brand on A, see on B after refresh
- [ ] Login shows company name without login if public
- [ ] Receipt preview contains brand name
- [ ] Schema migration + backup pre-upgrade (existing pipeline)

---

## 6. Хвиля 25 — Mobile / PWA Inventory 2.0 (E)

### Мета
Складські операції на телефоні без «міні-десктопу».

### 6.1 Shell
- Mobile bottom nav badges: offline queue count, low stock
- Safe-area already partial — audit all fixed UI
- `sw.js`: version bump; precache app shell chunks after lazy (workbox optional later)

### 6.2 Mobile inventory UX
- Full-viewport scan input (min-height 48px, font 1.25rem)
- Continuous scan mode (no modal confirm each line)
- Haptic `navigator.vibrate(15)` on success
- Progress: counted / expected (if variance API)
- Big post button sticky bottom

### 6.3 Offline
- Queue inventory lines local → flush on online (mirror POS offline pattern)
- Banner + retry

### 6.4 DoD
- [ ] Lighthouse PWA installable on Android Chrome
- [ ] Inventory 50 lines on mid phone without lag
- [ ] e2e mobile viewport project in Playwright
- [ ] docs user-guide mobile section

---

## 7. Хвиля 26 — Workflow & Attention OS (F)

### Мета
Користувач завжди знає «що зробити далі».

### 7.1 Attention center
- Dashboard attention list → full `/inbox` or panel
- Sources: open shifts, low stock, offline queue, agent offline, unread notifs, failed fiscal
- Actions: deep link + mark done

### 7.2 DayWizard 2.0
- Steps with state from API (shift open? receipts today? Z done?)
- Skip/done persistence per day

### 7.3 Saved views
```
localStorage / later server:
  products: { q, typeId, sort }
  warehouse: { warehouseId, lowOnly }
```
- Chips «Збережені»: «Без штрихкоду», «LOW», «Нові сьогодні»

### 7.4 Undo toast
- Archive product / clear doc lines: toast 5s with Undo
- Implement via toast store action button

### 7.5 KPI deep-link
- `/reports?from=&to=&tab=days`
- `/warehouse?low=1`
- Dashboard StatCard `to` with query

### 7.6 Document drafts server (optional late 26)
- `POST /api/documents` draft without post
- List drafts in DocumentsPage
- Replaces only-local wizard draft for multi-device

### 7.7 DoD
- [ ] Owner can clear all attention items in &lt; 3 clicks each
- [ ] Undo archive e2e
- [ ] DayWizard reflects real shift state

---

## 8. Хвиля 27 — A11y, density, focus (G)

### Мета
Каса доступна; офіс зручний довго сидіти.

### 8.1 A11y audit targets
- Contrast: `--text-muted` vs `--bg` ≥ 4.5:1 (adjust tokens)
- Focus trap in: pay drawer, command palette, combobox list, print preview, modals
- `aria-live="polite"` region for POS messages (scan ok/error)
- Skip link «До змісту»
- Reduced motion already — verify new animations

### 8.2 Modes
- `data-density` already; add **per-route override** (POS always compact/touch)
- `data-contrast="high"` optional
- Font scale: 100% / 112% / 125% in settings (css `html { font-size }`)

### 8.3 Keyboard
- F1 contextual section per route (ShortcutsHelp accepts `context`)
- Combobox: already arrows; verify with screen reader labels
- DataTable: optional j/k row focus later

### 8.4 DoD
- [ ] axe-core or playwright a11y checks on login, dashboard, pos, products
- [ ] Keyboard-only path: login → pos → pay drawer → confirm
- [ ] Contrast documented in tokens comment

---

## 9. Хвиля 28 — Insights / telemetry (H)

### Мета
Рішення про UX на даних, не на відчуттях.

### 9.1 Privacy-first local telemetry
```
POST /api/telemetry/event  { name, path, ms?, meta? }  // optional, settings.manage or always auth
// or pure local:
localStorage sft_metrics ring buffer last 500 events
```

Events (мінімум):
- `pos.pay_drawer_open` / `pos.pay_success` / `pos.pay_error`
- `pos.scan_ok` / `pos.scan_miss`
- `nav.command_palette` / `nav.workspace_switch`
- `doc.draft_restore` / `doc.post_success`
- `products.inline_save`

### 9.2 Admin view
- AdminTools: «Використання (локально)» — top events, funnel open→pay
- Export JSON

### 9.3 DoD
- [ ] Events fire without PII (no product names in meta if possible — ids only)
- [ ] Toggle telemetry off in settings
- [ ] No impact on POS latency (batch/beacon)

---

## 10. Наскрізні технічні теми

### 10.1 Testing strategy

| Рівень | Що |
|--------|-----|
| Unit | money format, listPage query builder, brand merge, pay change calc |
| Component | Combobox keyboard, DataTable server pager (vitest+RTL — **додати** якщо ще немає) |
| E2E Playwright | matrix: login, pos pay, products page, receipt, warehouse low, brand, mobile inventory |
| API | products/page skip-take, brand put/get, stock page |
| Perf | seed 5k products script; assert list timing manual/CI optional |
| A11y | axe on critical paths |

### 10.2 Feature flags (health.features)
Кожна хвиля додає string flags; UI може `if (features.includes(...))` для progressive.

### 10.3 Versioning
- wave 21…28 / semver 3.1.x …
- parity-checklist section per wave
- user-guide-ua delta

### 10.4 Bundle / performance budgets
| Metric | Budget |
|--------|--------|
| Initial JS gzip (cashier /pos) | ≤ 250 KB |
| Initial JS gzip (admin full) | ≤ 400 KB acceptable with lazy |
| Products first paint with data | ≤ 1.5 s LAN |
| POS scan→line visible | ≤ 100 ms local after API |

### 10.5 Security notes
- Brand logo upload: size limit, image/* only, no SVG script
- Telemetry: no passwords, no full card numbers
- Public brand GET: no secrets

### 10.6 i18n
- uk only OK; avoid string concat mid-sentence; prepare keys map later (not blocking)

---

## 11. Детальний backlog (tickets-ready)

### Wave 21
1. `ErrorPanel` + `FilterBar` components  
2. Migrate Tier1 pages (7 files)  
3. Migrate Tier2  
4. Migrate Tier3 Wave pages (batch)  
5. RequirePerm / forbidden polish  
6. e2e consistency smoke  
7. docs update  

### Wave 22
1. `ProductPageQuery` + `/api/products/page`  
2. Stock page API  
3. DataTable server mode  
4. ProductsPage wire-up  
5. WarehousePage wire-up  
6. DocumentWizard async combobox  
7. App.tsx React.lazy all heavy routes  
8. DB indexes check  
9. e2e pagination + chunk smoke  
10. health features  

### Wave 23
1. Quick items UI + storage  
2. Optional server quick items  
3. Camera scanner component lazy  
4. POS sale/return mode  
5. Denominations in pay drawer  
6. Sound mute  
7. Customer display throttle  
8. e2e + F1 docs  

### Wave 24
1. Schema brand keys / table  
2. Brand API + logo file store  
3. Client hydrate from server  
4. Print templates brand  
5. e2e multi-context brand  

### Wave 25
1. sw.js shell update  
2. Mobile inventory redesign  
3. Offline queue inventory  
4. Bottom nav badges  
5. Playwright mobile project  

### Wave 26
1. Attention inbox  
2. DayWizard API-driven  
3. Saved views  
4. Undo toast pattern  
5. KPI query deep links  
6. (opt) server drafts  

### Wave 27
1. Token contrast pass  
2. FocusTrap utility  
3. aria-live POS  
4. Font scale + high contrast  
5. Contextual F1  
6. a11y e2e  

### Wave 28
1. Event bus client  
2. Optional API ingest  
3. Admin metrics panel  
4. Privacy toggle  

---

## 12. Порядок впровадження (рекомендований)

```
21 Consistency ──► 22 Data Scale ──► 23 POS Next
         │                │
         └────► 24 Brand ─┘
                          │
                          └──► 25 Mobile
                          └──► 26 Workflow
                          └──► 27 A11y
28 Telemetry ───────────────────────── (паралельно з 21+)
```

**Якщо ресурс 1 людина:** 21 → 22 → 23 → 24 → 25.  
**Якщо 2 людини:** A робить 21+27, B робить 22; потім разом 23.

---

## 13. Метрики успіху (продукт)

| KPI | Зараз (орієнтир) | Ціль після 21–23 |
|-----|------------------|------------------|
| Час до першого чека (новий касир) | ? | &lt; 30 с з інструкцією F1 |
| Scan miss recovery | humanize error | + empty search CTA &lt; 2 с |
| Products page 10k SKU | ризик OOM/lag | page 50, smooth |
| Bundle initial | ~600 KB minified | lazy cashier path −40%+ |
| Support «де знайти X» | palette є | + workspaces used; attention inbox |
| Brand multi-PC | local only | server sync |

---

## 14. Що свідомо НЕ робимо в цьому roadmap

- Переписування на Redux/Next.js  
- Electron desktop shell (web+agent достатньо)  
- Повна offline ERP (лише POS/inventory queues)  
- AI-рекомендації закупівель (окрема R&D гілка)  
- Заміна SignalR  
- iOS-only native app  

---

## 15. Критерії старту імплементації

Перед кодом хвилі N:
1. Затвердити scope «in / out» з цього док  
2. Відкрити checklist у `docs/parity-checklist.md` секція draft  
3. Мінімум 1 e2e happy-path у DoD  
4. Не змішувати 2 хвилі в одному PR без потреби  

---

## 16. Перше рішення для стейкхолдера

Оберіть один стартовий пакет:

| Пакет | Хвилі | Навіщо |
|-------|-------|--------|
| **«Полир продукту»** | 21 | Швидко, видимо, низький ризик |
| **«Масштаб каталогу»** | 21+22 | Мережа з великим асортиментом |
| **«Каса 2.0»** | 21+23 | Максимум щоденного ROI касира |
| **«Мережа white-label»** | 21+24 | Кілька магазинів / франшиза |
| **«Повний retail OS»** | 21→25 | 2–3 місяці послідовно |

---

*Документ: `docs/ux-roadmap-wave21-plus.md`*  
*Пов’язані: `docs/parity-checklist.md` (v3.0), `docs/user-guide-ua.md`, plan session wave 20*
