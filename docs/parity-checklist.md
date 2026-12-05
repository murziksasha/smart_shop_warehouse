# SoftForTorg — паритетність і релізи

## v2.7 (хвиля 19) — done

### Wave 19 Pilot fiscal & smoke
- **BlockSaleOnFiscalFail** (PrroSettings, default true): Live fiscal fail → post **rollback**
- Checkbox sell/return errors via **MapFriendlyError**
- Print receipt: clear **message** + POS **«Повторити друк»**
- Settings: toggle block-on-fiscal-fail
- Schema **v18**, health **2.7.0-wave19**
- `docs/pilot-checklist-ua.md`
- Playwright: wave ≥ 19, sale/return API path

## v2.6 (хвиля 18) — done

### Wave 18 Shop-ready polish
- Version hygiene: health / Swagger / UI **2.6.0-wave18**
- **Role-filtered nav** (cashier minimal; merch/owner groups; «Усі модулі»)
- **День магазину** wizard on dashboard
- POS: **error beep**, humanized messages, **fiscal chip** (Mock/Live/off), pay options under «Ще…», scan focus
- **DataTable** on Products (sort, sticky header, column picker, CSV)
- Checkbox **friendly UA errors** (`MapFriendlyError`)
- Playwright: wave ≥ 18, day wizard, API sale smoke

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
