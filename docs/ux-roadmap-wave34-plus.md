# SoftForTorg — roadmap хвилі 34–38 (після v3.7)

**Статус:** 34–38 → **v4.2**; 39–53 → **v4.3–5.7** (див. `parity-checklist.md`).  
**База:** v3.7 / wave 33 / schema v22 → **schema v23**

---

## Огляд

| Хвиля | Код | Назва | Версія |
|-------|-----|-------|--------|
| **34** | OPS | Store Ops & Catalog I/O | 3.8 → part of 4.2 |
| **35** | POS | POS 3.0 | |
| **36** | NET | Multi-store Network | 4.0 milestone |
| **37** | SEC | Security & Admin OS | |
| **38** | QA | Quality & Production | **4.2.0-wave38** |
| **39** | DAY | Daily polish & imports | **4.3.0-wave39** |

```
34 OPS ──► 35 POS ──► 36 NET
                │
                └──► 37 SEC
38 QA (CI + unit) ────────────
39 DAY polish ────────────────
```

---

## Wave 34 — Store Ops

- `POST /api/import-export/products.xlsx?dryRun&matchBy` (multipart xlsx/csv)
- `POST /api/import-export/products-rows` (JSON, tests)
- Dry-run preview + apply; audit `import_xlsx`
- `POST /api/supplier-orders/from-low-stock` — чернетка приходу `[Замовлення постачальнику]`
- `POST /api/documents/bulk-post` — до 50 чернеток
- UI: Products **Імпорт Excel**, Warehouse LOW **Замовити постачальнику**, Documents bulk conduct

## Wave 35 — POS 3.0

- `GET /api/pos/sale-lookup?number` — пошук реалізації + рядки
- Return mode: lookup → partial lines → `POST .../sales/{id}/return`
- Line discount % на рядку кошика
- Live customer display (throttle 200ms → agent `/display`)
- `GET/PUT /api/pos/quick-items?stationCode` (AppSettings)

## Wave 36 — Multi-store

- `GET /api/warehouse/stock/compare` — matrix product × warehouse
- `POST /api/warehouse/transfer-request` — draft Transfer
- UI Warehouse tab **Порівняння**

## Wave 37 — Security Admin

- `Users.LastLoginAt` (schema **v23**)
- `POST /api/users/{id}/revoke-sessions` (TokenVersion++)
- `GET /api/users/role-templates`, `POST /api/users/from-template`
- `GET /api/security/password-policy`
- Audit page: entity deep-link; page filters entityType/userId

## Wave 38 — Quality

- `deploy/windows/ci.ps1` — test + lint + build (+ optional e2e)
- Unit: `Wave34to38Tests.cs`, `web/src/lib/moneyCalc.ts`
- e2e `ux-wave34-38.spec.mjs`
- Swagger version, health **4.2.0-wave38**, InformationalVersion sync

---

## DoD (усі хвилі)

- [x] health features flags
- [x] unit tests server
- [x] e2e API + UI smoke
- [x] parity + user-guide + README
- [x] schema upgrade v23 (LastLoginAt)

## Wave 39 — Daily polish (done)

- Partners XLSX import + price-list import
- Product duplicate, POS recent-sales chips
- Ops attention (drafts / failed fiscal) on dashboard
- Deep-links products/documents
- Stock compare Excel, Reports hooks fix
- GitHub Actions CI

## Non-goals

AI, Electron rewrite, full offline ERP, i18n framework.
