# AGENTS.md

Instructions for coding agents working in SoftForTorg (Торг Софт). Read this before changing code. Product docs live in `README.md` and `docs/`.

## What this is

Local trade-accounting web app for a shop: cash shifts, documents, stock, partners, reports, and optional fiscal (пРРО). UI copy and API error messages are Ukrainian.

- **Web:** React 19 + TypeScript + Vite (`web/`). Dev UI on `http://127.0.0.1:5173`.
- **API:** ASP.NET Core 8 (`server/`). `http://127.0.0.1:5080`. Serves the built SPA from `server/wwwroot`.
- **Shared:** permissions, roles, document enums (`shared/SoftForTorg.Shared/Contracts.cs`).
- **Agent:** local hardware worker (`agent/`) on `http://127.0.0.1:5088`. Printers and scales. Loopback only.
- **DB:** SQLite by default, PostgreSQL for LAN / several cash desks. Provider is `Database:Provider` in `server/appsettings.json`.

Current shipping line: server version **5.7.0-wave53**, schema **v23** (`SchemaUpgradeService.TargetVersion` and `DbSeeder.SchemaVersion` must stay equal).

## Layout

```
server/Controllers, Services, Domain, Data, Auth, Hubs
web/src/pages, components, api, store, styles
web/e2e          Playwright
tests/           xUnit (references the server project)
deploy/windows   start-all.ps1, ci.ps1, install scripts
docs/            glossary, parity, UX roadmaps (Ukrainian)
```

Do not hand-edit `bin/`, `obj/`, `web/node_modules/`, `web/dist/`, or `server/wwwroot/assets/`. Those are build outputs. After a UI change that must be served by the API, rebuild and copy:

```powershell
cd web
npm run build
cd ..
Remove-Item -Recurse -Force server\wwwroot -ErrorAction SilentlyContinue
Copy-Item -Recurse web\dist server\wwwroot
```

## Run

Requirements: .NET 8 SDK, Node.js 20+.

```powershell
dotnet run --project server
cd web; npm install; npm run dev
dotnet run --project agent   # optional
```

Vite proxies `/api` and `/hubs` to `127.0.0.1:5080`. Seed logins: `admin` / `admin` (owner), `cashier` / `cashier`. E2E depends on those.

PostgreSQL for multi-cashier: `docker compose up -d`, then set `Database:Provider` to `PostgreSQL`. Do not bind the API to `0.0.0.0` without TLS in front of it.

## Verify

```powershell
dotnet test SoftForTorg.sln -c Release --nologo
cd web
npm run test:unit
npm run lint
npm run build
```

Same gate as CI: `.\deploy\windows\ci.ps1` and `.github/workflows/ci.yml`.

Playwright expects the SPA at `SFT_BASE` (default `http://127.0.0.1:5080`). The API must already be running. `npm run test:e2e` does not start it. New user-facing behavior gets a spec under `web/e2e/` (see `ux-wave53.spec.mjs`: login via `/api/auth/login`, token in `localStorage` key `sft_token`).

## How a change is shaped

Match the surrounding wave. A small feature lands in the latest wave files (`Wave53Controller`, `Wave53Tests`, `ux-wave53.spec.mjs`) or the domain file that already owns that module. Do not restack old waves.

1. **Contract.** New permission or document enum goes in `Contracts.cs` and into `Permissions.All` when it is a permission.
2. **Domain.** Entity on `AppDbContext`. Prefer adding to the existing wave entity file for that area.
3. **Schema.** This repo does not use EF migrations. Add idempotent `CREATE TABLE` / `ADD COLUMN` in `SchemaUpgradeService` for **both** SQLite and PostgreSQL. Bump `TargetVersion` and `DbSeeder.SchemaVersion` together. Never call `EnsureDeleted` or wipe a user database. Startup already snapshots SQLite before an upgrade.
4. **API.** Controller action with `[RequirePermission(...)]`. Owner and admin bypass permission checks. Several permissions on one attribute are OR. Anonymous only for health, login, and other endpoints that are already anonymous. Return Ukrainian `message` strings.
5. **Health.** If the feature is part of a shipped wave, add its slug to `HealthController` `features` and keep `wave` in sync with the version in `SoftForTorg.Server.csproj` (`Version`, `InformationalVersion`).
6. **UI.** Call the API through `web/src/api/client.ts` (`api()`). Protect the route in `App.tsx` with the same permission string. Lazy-load new pages. User-visible text is Ukrainian. Colors and spacing come from `web/src/styles/tokens.css`, not one-off hex values.
7. **Tests.** xUnit for the rule (money, stock, period lock, permissions). Playwright for the click-path. Put `data-testid` on controls the spec needs.

Money is `decimal`. Stock movements go through `StockService`. Default is no negative stock (`Stock:AllowNegative` is false). Documents stay draft until post; posting is what moves stock and money.

## Auth and secrets

- JWT claim `perm` for rights, `tv` for token revocation after password change. Client stores the token as `sft_token`.
- Do not commit a real `Jwt:Key`. Production uses env `SOFTFORTORG_JWT_KEY` (32+ characters). Empty key in `appsettings.json` is the dev default.
- Integration secrets are stored as `enc:v1:…` via `SecretProtector`. Do not log them or return them from API.
- Hardware agent key is header `X-Agent-Key` when `Agent:ApiKey` is set. Agent listens on loopback only.

## UI behavior worth preserving

- Live updates: SignalR hub `/hubs/app` (`stockChanged`, `productChanged`, `documentEvent`, `toast`).
- Session timeout, 401 redirect, and 403 copy already live in `client.ts` and `App.tsx`. Reuse them.
- Role-gated nav and `RequirePerm` must agree with the API attribute. A page that the API forbids should not be linked for that role.
- POS is the cashier path. Keep its initial bundle small (lazy routes). Do not block a sale on a non-fiscal failure when fiscal mode is mock. Live fiscal failure already blocks the sale (wave 19).

## Working agreements

- Change only what the task needs. Leave unrelated waves, generated assets, and docs alone.
- Comments in code are rare. Add one only for a constraint the next reader cannot see (schema dialect, fiscal rule).
- PowerShell 5.1: chain with `;`, not `&&`.
- Do not commit `appsettings.*.json` secrets, SQLite database files, or Playwright `test-results/`.
- Glossary for domain words: `docs/domain-glossary-ua.md` (прихід, реалізація, проведення, черга, каса). Use those words in UI, not invented synonyms.
