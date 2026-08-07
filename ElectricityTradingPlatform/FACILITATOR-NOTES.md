# FACILITATOR-NOTES.md — Electricity Trading Platform (Workshop 2 starting state)

> **Do not show this file to participants.** It is the answer key for guiding
> Lab 1 (twelve-factor assessment) and Lab 2/3 (decomposition) discussion.
> The application itself contains **no** comments naming these issues — that
> is intentional. Participants should discover them by reading the code.

All paths are relative to the project root `ElectricityTradingPlatform/`.

---

## Issue 1 — Cross-module direct table reads

- **Where:** `Modules/Settlement/SettlementService.cs`
  - `ReconcileExecutedOrdersAsync()` reads `_db.TradeOrders` directly at
    lines **27–29** and **40**.
- **What it does:** Settlement queries the Orders module's table to find
  matched orders instead of going through any Orders-module method or API.
- **Intentional aha:** There is no boundary preventing this. The settlement
  service reaches into another module's data because the DbContext is shared
  and nothing stops it. Lab 2's "modular monolith vs microservices" discussion
  should ask: *what owns the order table, and how does Settlement legitimately
  learn about matched orders?* (Domain event / outbox would be the fix.)

---

## Issue 2 — Cross-module direct table writes

- **Where:** `Modules/Notifications/NotificationService.cs`
  - `NotifyAsync()` writes `order.NotificationSent = true;` at line **58**.
- **What it does:** Notifications both reads the order (argument) and writes a
  flag back onto the Orders module's table. This is the stronger version of
  Issue 1 — a module mutating state it does not own.
- **Intentional aha:** Two modules now share write access to one row's
  columns. If Orders later adds its own notification tracking, the two will
  conflict or silently overwrite. Decomposition lab should ask: *who is the
  single writer for a TradeOrder row?*

---

## Issue 3 — Synchronous, in-process cross-module call chains

- **Where:** `Modules/Orders/OrderService.cs`
  - `SubmitOrderAsync()` calls, in the same method/request/transaction:
    - `_pricing.GetCurrentPriceAsync(commodity)` — line **73**
    - `_notifications.NotifyAsync(order)` — line **93**
    - `_settlement.ReconcileExecutedOrdersAsync()` — line **94**
- **What it does:** Order submission's success and latency are coupled to the
  pricing, notifications, and settlement code paths. None can be changed,
  scaled, or made async independently.
- **Intentional aha:** One "simple" order submit fans out into four modules.
  This is the classic synchronous-coupling problem that motivates async
  messaging. The latency cost is *demonstrable* — see the load test.

---

## Issue 4 — One module's load affects everyone

- **Where:** `Modules/Reporting/ReportingService.cs`
  - `BuildDailySummaryAsync()` (line **30**) loads all four tables into memory
    (lines **32–35**) and recomputes a heavy in-memory aggregation on *every*
    call. No caching, no offload.
  - The heavy part is `BuildIntradayCurve()` (line **134**) and
    `RollingVolatility()` — a 1440-point reconstructed intraday curve with a
    rolling window per commodity (line **12**, `CurvePointsPerCommodity`).
  - Called synchronously on every `/Reports/Daily` page load via
    `Pages/Reports/Daily.cshtml.cs`.
- **What it does:** Because Reporting runs in the same process and thread pool
  as everything else, hammering `/Reports/Daily` saturates worker threads and
  measurably slows order submission.
- **Intentional aha:** Reproduced with `./load-test.sh` — expect ~3x+ slower
  order submission while the report is under load. This is the "shared
  resource / one module's blast radius" point for decomposition. Fixes to
  discuss: caching, async/off-process computation, moving to a dedicated
  service, or pushing aggregation to SQL.

---

## Issue 5 — Semantic drift on a shared field

- **Where:** `TradeOrder.Status == Executed` is read three ways:
  - `Modules/Orders/OrderService.cs` line **85** — *trade matched* (sets it).
  - `Modules/Settlement/SettlementService.cs` line **28** — *ready to invoice*.
  - `Modules/Reporting/ReportingService.cs` lines **75–76** and **110** — *counts
    toward today's traded volume*.
  - (Also `Modules/Notifications/NotificationService.cs` line **39** — *worth an
    execution alert*.)
- **Intentional aha:** One enum value carries several unstated contracts.
  Nobody documented them; the meaning is only visible when the call sites are
  read side by side. Decomposition lab should surface: a status change event
  with explicit semantics, or per-module state, is cleaner than a shared
  mutable enum.

---

## Issue 6 — No enforced module boundaries

- **Where:** Whole project. One `.csproj`, one assembly, all five modules in
  `Modules/`. No `internal` visibility restrictions, no architectural tests,
  no project references between modules.
- **Intentional aha:** The folders make it *look* modular, but nothing
  enforces the boundary. Any service can `using` any other module (as
  Issues 1–3 do). This is what makes the "modular monolith" alternative a
  genuinely discussable option: the seams already exist as folders; hardening
  them (internal APIs, interfaces, tests) is a real choice versus splitting
  into microservices.

---

## Twelve-factor baseline (must remain intact — do not regress)

- **Externalized config:** `Configuration/TradingSettings.cs` bound via
  `IOptions<T>` in `Program.cs` from `appsettings.*.json` / env vars. Nothing
  hardcoded in services (`TradingOptions.MaxOrderValue`, `MarketDataFeedOptions`).
- **Structured logging:** `ILogger<T>` throughout all services and background
  jobs. No `Console.WriteLine`.
- **Stateless processes / backing service:** SQLite `trading.db` via EF Core is
  the single source of truth. `TradingPlatformDbContext` holds all tables.
  `SeedData` runs on first startup if the store is empty. No in-memory state.
- **Disposability:** `MarketPriceFeedBackgroundService` honors
  `CancellationToken` and stops promptly (verified in logs: "feed stopped").
  App exits cleanly on Ctrl-C.
- **Health:** `GET /health` in `Program.cs` calls `db.Database.CanConnectAsync`
  and returns `200 healthy` / `503 degraded`, reflecting real DB reachability.

---

## Demo / load-test cheat sheet

```bash
cd ElectricityTradingPlatform
./run.sh &                                   # start app (default http://localhost:5000)
curl http://localhost:5000/health            # healthy
./load-test.sh http://localhost:5000         # shows baseline vs under-load latency
```
The load script hammers `/Reports/Daily` with 32 concurrent requests while
measuring order-submission latency. Expected output: a ≥1.5x (typically ~3x)
slowdown, demonstrating Issue 4 concretely.

## Facilitation tips

- Let participants read `Modules/*/` folder-by-folder first; most will say
  "this looks modular." Then have them trace what data `SettlementService`,
  `NotificationService`, and `OrderService` actually touch — the folder lines
  collapse immediately.
- Use the load test as the visceral "one module hurts everyone" moment before
  any architectural discussion.
- In Lab 2, drive toward: "the boundaries are folders today; what would make
  them real — and does that change if these become separate services?" The
  five planted issues map to five concrete decomposition decisions.
