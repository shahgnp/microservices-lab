# Lab 1 — Understand the monolith application

> Goal: run the **original modular monolith** and understand its features,
> module structure, and where a *service boundary* would be drawn for a
> domain-driven decomposition.

## 0. Prerequisites

- .NET 10 SDK installed (`dotnet --version`).
- Project location: `microservices/ElectricityTradingPlatform/`.
- Everything assumes the default URL `http://localhost:5000`.

---

## Part 1 — Run the monolith

**Step 1.** Open a terminal and start the app:

```bash
cd ElectricityTradingPlatform
./run.sh
```

**Step 2.** Confirm it is healthy:

```bash
curl http://localhost:5000/health
```

Expected:

```json
{"status":"healthy","backingStore":"sqlite"}
```

**Step 3.** Open the UI at `http://localhost:5000`. You should see the home
page. On first start the app creates `trading.db` and seeds sample data.

> Leave this terminal running for the rest of the lab.

---

## Part 2 — Understand the features (modules)

The monolith is organised into five modules under `Modules/`. Explore each and
note what it owns.

| Module | Responsibility | Where to observe it |
| ------ | -------------- | ------------------- |
| `Orders` | Create/list orders, match against the market price, decide `Draft`/`Submitted`/`Executed`/`Cancelled`. | `/Orders`, `/Orders/Create`, `/Orders/Details/{id}` |
| `Pricing` | Owns `MarketPrices`; a background feed ticks the current price every ~5s; `PricingService` reads it. | `/Reports/Daily` → Current prices; server console (`Price tick ...` lines) |
| `Settlement` | Creates a settlement for every executed order. | `/Settlements` |
| `Notifications` | Records an `OrderSubmitted`/`OrderExecuted` notification per order. | `/Notifications` |
| `Reporting` | Aggregates orders/settlements/notifications/prices into the daily summary. | `/Reports/Daily` |

**Task A — trace one order end to end.** Create an order at or below the live
market price so it executes:

```bash
curl -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"trader":"Aurora Energy","commodity":"Intraday","volume":50,"price":98.0,"side":"Sell"}'
```

Expected: `201` with `"status":"Executed"`. Then confirm the downstream effects
appeared:

```bash
curl http://localhost:5000/api/orders        # the order is listed
curl http://localhost:5000/Settlements        # a settlement exists for it
curl http://localhost:5000/Notifications      # a notification exists for it
```

**Observe:** one process and one shared database (`trading.db`) serve Orders,
Pricing, Settlement, Notifications, and Reporting. All five modules read and
write the same store via a single `TradingPlatformDbContext`.

**Task B — watch the price feed.** Look at the server console. Every ~5 seconds
you should see `Price tick ...` lines as `MarketPriceFeedBackgroundService`
drifts the current price. Refresh `/Reports/Daily` to see the **Current prices**
table change.

---

## Part 3 — Understand the service boundary

> A *service boundary* is the line around a cohesive domain capability that
> could be extracted into its own deployable unit. The boundary should group
> things that change together and hide the things that don't need to be known
> by other modules.

**Step 1.** Inspect `Program.cs` and `Data/TradingPlatformDbContext.cs`. Note
that all module services are registered in one DI container and all entities
live in one `DbContext`.

**Step 2.** Identify the boundaries by asking: *what could be deployed,
versioned, and scaled independently?*

- **Pricing** is the strongest candidate: it owns `MarketPrices`, generates
  prices via a background loop, and is consumed only through
  `PricingService.GetCurrentPriceAsync`. Nothing else reads its internals.
  This is a clean seam.
- **Orders, Settlement, Notifications, Reporting** are tightly coupled to the
  shared order/settlement tables and to each other, so drawing a clean boundary
  between them is harder.

**Step 3.** Fill in the table:

| Candidate service | Owns (data / behaviour) | Consumed by | Good boundary? Why? |
| ----------------- | ----------------------- | ----------- | ------------------- |
| Pricing           | `MarketPrices` + background feed | Orders (for match), Reporting (for display) | **Yes** — cohesive, hidden internals, replaceable source |
| Settlement        | `Settlements`           | Order lifecycle | ? |
| Notifications     | `Notifications`         | Order lifecycle | ? |
| Reporting         | reads all tables        | UI only      | ? |

> For this lab, note the **Pricing** boundary. Lab 2 extracts exactly that
> module into a microservice and compares the two.

---

## Part 4 — Stop the app

Press `Ctrl+C` in the app terminal, or:

```bash
pkill -f ElectricityTradingPlatform.dll
```

## Summary questions

1. What are the five modules, and what does each own?
2. How do the modules share data? (Hint: one `DbContext` / one SQLite file.)
3. Which module is the cleanest candidate for extraction, and why?
