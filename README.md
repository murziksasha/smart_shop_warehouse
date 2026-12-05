# SoftForTorg (Торг Софт)

Локальна web-програма обліку торгівлі: логіка торгового обліку (касові зміни, документи, склад, пРРО) з **сучасним UI/UX v3.0** (не клон десктоп-шаблону Торгсофт).

- **Клієнт:** браузер (React)
- **Сервер:** ASP.NET Core 8 (API + static UI)
- **БД:** SQLite (1 ПК) або PostgreSQL (LAN / кілька кас)
- **Обладнання:** локальний Hardware Agent на кожній касі

## Швидкий старт (розробка)

### Вимоги
- .NET 8 SDK
- Node.js 20+

### 1. API

```powershell
cd server
dotnet run
```

API: http://127.0.0.1:5080  
Swagger (Development): http://127.0.0.1:5080/swagger  

### 2. Web UI

```powershell
cd web
npm install
npm run dev
```

UI: http://127.0.0.1:5173 (проксі `/api` → API)

### 3. Hardware Agent (опційно)

```powershell
cd agent
dotnet run
```

http://127.0.0.1:5088/health

### Облікові записи (seed)

| Логін   | Пароль  | Роль    |
|---------|---------|---------|
| admin   | admin   | Власник |
| cashier | cashier | Касир   |

## UI v5.7 (хвилі 20–53)

| Хвиля | Що |
|-------|-----|
| 20–33 | UX OS … WebAuthn, Audit UI (schema v22) |
| 34–38 | Import XLSX, POS 3.0, multi-store, sessions, CI (schema v23) |
| 39–42 | Imports, inbox, palette v2, hours report, dash actions |
| 43–52 | Margin, promos, favorites, stock-by-type |
| **53** | **Period status**, return reasons, supplier payables, sales WoW |

Дорожня карта: `docs/ux-roadmap-wave34-plus.md`.  
E2E: `ux-wave53.spec.mjs` + попередні. CI: `.\deploy\windows\ci.ps1` / GitHub Actions.

## Сценарій «день магазину»

1. Увійти як `admin`
2. **Прихід** — додати демо-товари на склад і провести
3. **Каса** — відкрити зміну, відсканувати `4820000000001`, продати
4. **Склад** — перевірити залишки
5. **Документи** — журнал приходів і реалізацій

## Режими БД

`server/appsettings.json`:

```json
"Database": {
  "Provider": "Sqlite"
}
```

Для LAN / кількох кас:

```json
"Database": {
  "Provider": "PostgreSQL"
},
"ConnectionStrings": {
  "PostgreSQL": "Host=SERVER_IP;Port=5432;Database=softfortorg;Username=...;Password=..."
},
"Urls": "http://0.0.0.0:5080"
```

На касах відкривати `http://SERVER_IP:5080` (після `npm run build` і копіювання `web/dist` у `server/wwwroot`) або dev-проксі.

## Збірка UI в сервер

```powershell
cd web
npm run build
# скопіювати dist → server/wwwroot
```

```powershell
# PowerShell
Remove-Item -Recurse -Force server\wwwroot -ErrorAction SilentlyContinue
Copy-Item -Recurse web\dist server\wwwroot
```

Після цього достатньо `dotnet run --project server`.

## Структура

```
SoftForTorg/
  server/     # ASP.NET Core API
  web/        # React + TypeScript
  agent/      # Hardware Agent (stub)
  shared/     # спільні enum/permissions
  docs/       # глосарій, parity checklist
  deploy/     # Windows install scripts
```

## Дорожня карта

Див. `docs/parity-checklist.md` та `docs/ux-roadmap-wave34-plus.md` (хвилі 34–38).

- **Хвиля 0:** каркас, auth, UI shell ✅
- **Хвиля 1:** товари, POS, документи, склад, звіти, бекап, друк ✅
- **Хвиля 2:** мережа, рахунки, маркетинг, пРРО, offline ✅
- **Хвиля 3:** місця/S/N/ремонт, виробництво, ТТН, маркетплейси, банк, зарплата, ПН, PWA ✅
- **Хвиля 4:** періоди, шаблони, звіти+, offline інвент, Ctrl+K, теми, docs ✅
- **Хвиля 5:** сторно, RBAC UI, hybrid offline POS, Docker PG, unit tests, health/ready ✅ — **v1.1**
- **Хвиля 6:** SignalR, bulk reprice, EAN-13, дебіторка, audit CSV, agent drivers, RBAC API ✅ — **v1.2**
- **Хвиля 7:** price history, auto-backup, supplier orders, day-close, integrations UI, smoke E2E ✅ — **v1.3**
- **Хвиля 8:** schema upgrade (no wipe), Checkbox live, COM scales, Playwright ✅ — **v1.4**
- **Хвиля 9:** Checkbox sign-in, CAS/DIGI scales, Windows Services installer ✅ — **v1.5**
- **Хвиля 10:** update check, multi-store catalog/stock sync, tray status ✅
- **Хвиля 11:** integrity scan, product archive, sales-by-cashier ✅
- **Хвиля 12 / v2.0:** diagnostics, vacuum, release package, Admin UI ✅
- **Хвиля 13 / v2.1:** МЕДОК export, cashier stations, ZPL labels ✅
- **Хвиля 14 / v2.2:** production hardening (stock, backup verify, shift, winspool) ✅
- **Хвиля 15 / v2.3:** POS fullscreen, role home, server held checks, CSV, notifs ✅
- **Хвиля 16 / v2.4:** cash book, settlements, distribute, serial-on-sale ✅
- **Хвиля 17 / v2.5:** NP live TTN, inventory variance/recount, Prom import polish ✅
- **Хвиля 18 / v2.6:** shop-ready polish — role nav, day wizard, POS fiscal chip + error sound, DataTable, Checkbox friendly errors ✅
- **Хвиля 19 / v2.7:** pilot fiscal — block sale on live fiscal fail, print retry, pilot checklist ✅
- **Хвиля 18 / v2.8:** security hardening, self-password, token revoke, secret encrypt, onboarding, UI/UX ✅
- **Хвиля 18+:** API timeout/403, ErrorBoundary, confirm modal, debounced search, idle session, F1 help, warehouse DataTable ✅
- **Хвиля 19 / v2.9:** inline product edit (PATCH), SignalR live-stock client, Playwright login/POS e2e ✅
- **Хвиля 19+:** partners inline PATCH, DocumentWizard scan+totals, reports date range+CSV, recent nav ✅
- **Хвиля 19++:** warehouse min/max inline, transfer/invoice wizards, e2e receipt-transfer ✅

## Швидкий старт (все разом)

```powershell
.\deploy\windows\start-all.ps1
# або: cd server; dotnet run   +   cd agent; dotnet run
```

Посібник: `docs/user-guide-ua.md`

## Хвиля 3–4 — що вміє

| Модуль | API / UI |
|--------|----------|
| Місця зберігання | `/api/locations`, меню «Місця» |
| Серійники / гарантія | `/api/serials` |
| Ремонт | `/api/repairs` + запчастини зі складу |
| Виробництво | техкарти, замовлення, `produce` |
| ТТН | НП live (API key, mock off) / Укрпошта mock |
| Маркетплейси | Prom live/mock sync → bulk import у продаж + CRM |
| Розсилки | SMS/Viber/Email campaigns |
| Банк | Приват/Mono import + auto-match |
| Мін. залишки | low stock + auto-order |
| Зарплата | % від продажів + оклад |
| Податкові | ПН 20% + XML Ф1 |
| PWA | `/mobile/inventory` + service worker |
| пРРО | Mock + **Checkbox** provider |

## Безпека (обовʼязково перед продакшеном)

| Пункт | Дія |
|-------|-----|
| JWT | `Jwt:Key` (32+ символів) або env `SOFTFORTORG_JWT_KEY` — **не** дефолтний dev-ключ |
| Паролі | Self-service `/api/auth/change-password`; демо-паролі → `MustChangePassword`; політика мін. 8 символів |
| Token revoke | Claim `tv` + `User.TokenVersion` (інвалідація після зміни пароля) |
| Секрети | AES-GCM at-rest (`enc:v1:…`) для пРРО / інтеграцій; ключ = JWT key або `Security:DataProtectionKey` |
| Agent | Опційно `Agent:ApiKey` + `HardwareAgent:ApiKey` (заголовок `X-Agent-Key`) |
| Мережа | За замовч. bind `127.0.0.1:5080`; для LAN — reverse proxy + TLS |
| CORS | У проді `Cors:Origins` (або same-origin SPA з `wwwroot`) |
| RBAC | Claim `perm`; Wave3/4/17 + core API; owner/admin bypass |
| Login | Rate limit; CSP + security headers на SPA |
| Onboarding | `/api/onboarding/*` — перший запуск (компанія, склад, пароль) |

Swagger лише в Development. Hardware Agent слухає тільки `127.0.0.1`.

### Live stock (SignalR)

- Hub: `/hubs/app` (JWT Bearer або `?access_token=`)
- Події: `stockChanged`, `productChanged`, `documentEvent`, `toast`
- UI: pill **⚡ Live**, оновлення «Склад» / «Товари» без перезавантаження

### E2E

```powershell
cd web
npm install
npm run test:e2e:install
# API+SPA на 5080:
npm run test:e2e
```

### TLS (LAN)

```text
[Каса браузер] --HTTPS--> [Caddy/nginx] --HTTP--> [API 127.0.0.1:5080]
```

Не відкривайте API на `0.0.0.0` без reverse proxy і TLS.

## Ліцензія

Приватний проєкт для власного бізнесу.
