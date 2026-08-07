# Software Architecture

## Overview

The platform is a **modular monolith**: a single ASP.NET Core 10 process that
contains five business modules. Each module has its own folder, entity,
service, and UI pages, but they all compile into **one assembly**, share **one
`TradingPlatformDbContext`**, and run inside **one process / one DI container**.

This is intentional. The folder structure makes the codebase read as "somewhat
modular," while the data model and the call flow cross those folder boundaries
freely. The gap between the *visual* module boundaries and the *actual* shared
state is central to the Workshop 2 decomposition exercise.

## Modules

```
Modules/
  Orders/          TradeOrder, OrderService, Pages, Api
  Pricing/         MarketPrice, PricingService, MarketPriceFeedBackgroundService
  Settlement/      Settlement, SettlementService, Pages
  Notifications/   Notification, NotificationService, Pages
  Reporting/       ReportingService, Pages
```

| Module         | Owns/creates        | Notes                                           |
| -------------- | ------------------- | ----------------------------------------------- |
| Orders         | `TradeOrder`        | CRUD + submission flow                          |
| Pricing        | `MarketPrice`       | Background feed writes ticks on a loop          |
| Settlement     | `Settlement`        | Created when an order is matched                |
| Notifications  | `Notification`      | In-app alerts on order/settlement events        |
| Reporting      | *(none — aggregates)* | Daily summary across the other tables         |

## Shared data model

One SQLite database (`trading.db`) is the single source of truth. The
`TradingPlatformDbContext` in `Data/` exposes DbSets for **all** modules:

```text
TradeOrders      (Id, Trader, Commodity, Volume, Price, Side, Status,
                  SubmittedAtUtc, ExecutedAtUtc, NotificationSent)
MarketPrices     (Commodity, CurrentPrice, UpdatedAtUtc)
Settlements      (Id, OrderId, Amount, Status, SettledAtUtc)
Notifications    (Id, RecipientTrader, Message, Type, SentAtUtc, Read)
```

Because every module's service receives the same scoped `DbContext`, any
service can reach any table without going through the owning module.

## Service wiring

Services are registered in `Program.cs`:

```csharp
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<SettlementService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<ReportingService>();
builder.Services.AddHostedService<MarketPriceFeedBackgroundService>();
```

The `MarketPriceFeedBackgroundService` is the only hosted job. It runs on its
own loop, creates a scope per tick to get a `DbContext`, and honors
`CancellationToken` so it stops promptly on shutdown.

## Request flow (order submission)

1. `POST /api/orders` or the Create page calls `OrderService.SubmitOrderAsync`.
2. The order is validated against the configured trading limit.
3. `PricingService` is consulted for the live market price of the commodity.
4. The order is marked `Executed` if it meets the match rule; otherwise it
   stays `Submitted`.
5. `NotificationService` records order notifications and flags the order row.
6. `SettlementService` reconciles executed orders and creates settlements.

Steps 3–6 all run synchronously inside the same request and the same implicit
transaction, which couples order submission to the other modules' code paths.

## Price source: local vs remote

The monolith can source prices two ways, controlled by `Features:UseRemotePricing`
(default `false`):

- **Local (`false`):** the monolith owns its prices. `InProcessPriceProvider`
  reads the `MarketPrices` table, and `MarketPriceFeedBackgroundService` keeps
  it fresh. The `MarketPriceFeedBackgroundService` is only registered in this mode.
- **Remote (`true`):** the monolith keeps no local price store of its own.
  `IPriceProvider` is `RemotePriceProvider`, which fetches every price from the
  PricingService over HTTP (with timeout, one retry, and last-known-price
  fallback). The in-process feed is **not** registered, so no local
  `MarketPrices` rows are written. Note: the `MarketPrice` entity is still part
  of the schema, so `EnsureCreated()` creates the (unused) table; readers such
  as `ReportingService` still query it and would show it empty.

## Background feed

In local mode only, `MarketPriceFeedBackgroundService` updates the current price
of each tracked commodity every `TickIntervalSeconds` (default 5s) via a random
walk around a configured baseline. Settings come from the `MarketDataFeed`
configuration section (see `Configuration/TradingSettings.cs`).

## Reporting & load characteristics

`/Reports/Daily` loads the order, settlement, notification, and price tables
into memory and recomputes the daily summary on every request, with no caching.
Because it runs in the same process and thread pool as everything else,
hammering that page measurably slows other requests (e.g., order submission).
See `load-test.sh` for a demonstration.

## Configuration

All settings are externalized. `Program.cs` binds typed options via
`IOptions<T>`:

- `TradingLimits:MaxOrderValue` → `TradingOptions`
- `MarketDataFeed:*` → `MarketDataFeedOptions`

Values can be overridden per environment with `appsettings.<env>.json` or
environment variables. The SQLite connection string comes from
`ConnectionStrings:Default`.

## Seeding

`SeedData` populates a fresh database with demo orders, settlements,
notifications, and market-price baselines. It runs after `EnsureCreated()` and
only when the store is empty (`TradeOrders` has no rows). Two toggles control it:

- `SeedData:Enabled` (default `true`) — master switch. Set `false` to skip all
  seeding.
- `SeedData:MarketPrices` (default `true`) — when `Enabled` is true, set this to
  `false` to seed everything **except** the `MarketPrices` baseline rows (useful
  in remote-pricing mode, where the monolith should not own prices).

Example for remote mode without a local price store:

```json
"SeedData": { "Enabled": true, "MarketPrices": false }
```

Toggles only apply to a fresh create — delete an existing `trading.db` for them
to take effect.

## Twelve-factor properties

- Config via environment / `IOptions<T>` — no hardcoded values in services.
- Structured logging with `ILogger<T>` throughout.
- Stateless processes; SQLite is the single backing store.
- Graceful shutdown; the background feed cancels promptly.
- `/health` reflects real dependency (DB) status.
