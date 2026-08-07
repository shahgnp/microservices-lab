# Electricity Trading Platform

A single-process **modular monolith** for electricity trading, built with
ASP.NET Core 10 (Razor Pages + minimal APIs) on .NET 10. It runs five business
capabilities together in one deployable: order management, pricing / market
data, settlement & invoicing, notifications, and reporting & analytics.

This codebase is the **starting state for Workshop 2**, which explores
decomposing a monolith into microservices. The modules are deliberately
organized into folders while sharing one database and one process.

## What it does

- **Orders** — create, list, and inspect trade orders for electricity
  commodities (Day-Ahead Peak, Base Load, Intraday, Renewable Offtake).
- **Pricing** — a background service writes simulated market price ticks to
  the shared store on a loop.
- **Settlement** — a settlement is created automatically when an order is
  matched.
- **Notifications** — in-app alerts for order and settlement activity.
- **Reporting** — a daily trading summary aggregated across the other modules.

## Tech stack

- ASP.NET Core 10, Razor Pages, minimal APIs
- EF Core 10 with SQLite (`trading.db`)
- No message broker, no containers, no cloud dependencies

## Getting started

Prerequisites: a .NET 10 SDK and the ASP.NET Core 10 runtime (see
[`docs/deployment-wsl.md`](deployment-wsl.md)).

```bash
# run from the project root
./run.sh
```

The app starts on `http://localhost:5000` by default (override with the
`ASPNETCORE_URLS` environment variable). On first start it creates the SQLite
file and seeds sample data automatically.

## Key entry points

| Path                          | Purpose                              |
| ----------------------------- | ------------------------------------ |
| `/`                           | Dashboard                            |
| `/Orders`                     | Order list / create                  |
| `/Settlements`                | Settlement list / details            |
| `/Notifications`              | In-app notifications                 |
| `/Reports/Daily`              | Daily trading report                 |
| `/api/orders`                 | Orders API                           |
| `/health`                     | Health check (reflects DB status)    |

See [`docs/api-endpoints.md`](api-endpoints.md) for details.

## Documentation

- [`docs/software-architecture.md`](software-architecture.md) — module
  layout, data model, and how the pieces fit together.
- [`docs/deployment-wsl.md`](deployment-wsl.md) — deploying on WSL, including
  system requirements.
- [`docs/api-endpoints.md`](api-endpoints.md) — REST endpoints and payloads.
- [`docs/interactions.md`](interactions.md) — step-by-step instructions for
  using the platform (create/execute orders, view data, run the load test).

## Project layout

```
ElectricityTradingPlatform/
  Program.cs
  appsettings.json                 # configuration (overridable via env vars)
  Configuration/                   # typed settings (IOptions<T>)
  Data/                            # shared DbContext + seed data
  Modules/
    Orders/                        # trade orders
    Pricing/                       # market prices + feed background service
    Settlement/                    # settlements & invoicing
    Notifications/                 # trader alerts
    Reporting/                     # daily analytics
  Pages/                           # Razor Pages UI
  wwwroot/                         # static assets
  docs/                            # this documentation
```

## Running the load test

See [`load-test.sh`](../load-test.sh). It hammers the report page with
concurrent requests while measuring order-submission latency, to demonstrate
how one module's load can affect the rest in a single-process deployment.

```bash
./load-test.sh http://localhost:5000
```
