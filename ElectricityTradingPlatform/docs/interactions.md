# Interaction Guide

A practical how-to for working with the Electricity Trading Platform: creating
orders, executing them, and viewing the results across the UI, API, and CLI.

Everything here assumes the app is running (see
[`deployment-wsl.md`](deployment-wsl.md)) on the default URL
`http://localhost:5000`.

---

## 1. Starting the app

```bash
cd ElectricityTradingPlatform
./run.sh
```

The app listens on `http://localhost:5000`. Override the port if needed:

```bash
ASPNETCORE_URLS=http://localhost:5099 ./run.sh
```

On first start it creates `trading.db` and seeds sample data automatically.

---

## 2. Quick health check

Confirm the app is up and the database is reachable:

```bash
curl http://localhost:5000/health
```

- `{"status":"healthy","backingStore":"sqlite"}` → all good.
- `503` / `{"status":"degraded",...}` → the SQLite store is unreachable.

---

## 3. Creating an order

**Via the UI:** open `http://localhost:5000/Orders/Create`, fill in Trader,
Commodity, Side (Buy/Sell), Volume (MW), Price (EUR/MWh), and click
**Submit Order**.

**Via the API:**

```bash
curl -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"trader":"Aurora Energy","commodity":"Intraday","volume":50,"price":99.0,"side":"Sell"}'
```

The response is the created order. Validation rules:

- `commodity` must be a known value (e.g. `Day-Ahead Peak`, `Base Load`,
  `Intraday`, `Renewable Offtake`).
- `volume` and `price` must be positive.
- The order is **rejected** if its total value (`volume × price`) exceeds the
  configured trading limit (`TradingLimits:MaxOrderValue`, default 500000).

---

## 4. Executing an order

Execution is automatic and happens at submission (see
[`software-architecture.md`](software-architecture.md)). An order becomes
`Executed` when its **price ≤ the commodity's current market price**;
otherwise it stays `Submitted`.

**Steps to get an order executed:**

1. Find the live price for your commodity. The easiest place is
   `http://localhost:5000/Reports/Daily` → **Notable price movements** (the
   `Close` value is derived from the current price). Alternatively, check the
   market feed in the server console (it logs price ticks).
2. Submit an order priced at or below that figure.

Example — if Intraday is around 99:

```bash
curl -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"trader":"Aurora Energy","commodity":"Intraday","volume":50,"price":98.0,"side":"Sell"}'
```

Expect `"status":"Executed"`. The live price drifts every ~5 seconds, so if an
order stays `Submitted`, re-submit with a price at/under the updated market
price.

---

## 5. What happens after execution

When an order executes, the platform automatically:

1. Records a **notification** (`OrderExecuted`) for the trader — view at
   `http://localhost:5000/Notifications`.
2. Creates a **settlement** for the order — view at
   `http://localhost:5000/Settlements`, or on the order's details page
   (`/Orders/Details/{id}`), which lists its settlements.

---

## 6. Viewing data

| What                    | Where                                  |
| ----------------------- | -------------------------------------- |
| Order list (all states) | `http://localhost:5000/Orders`         |
| Create order            | `http://localhost:5000/Orders/Create`  |
| Order details           | `http://localhost:5000/Orders/Details/{id}` |
| Settlements             | `http://localhost:5000/Settlements`    |
| Settlement details      | `http://localhost:5000/Settlements/Details/{id}` |
| Notifications           | `http://localhost:5000/Notifications`  |
| Daily trading report    | `http://localhost:5000/Reports/Daily`  |

List submitted orders via the API:

```bash
curl http://localhost:5000/api/orders
```

---

## 7. Understanding statuses

| Status      | Meaning                                          |
| ----------- | ------------------------------------------------ |
| `Draft`     | Not submitted (sample data only).                |
| `Submitted` | Submitted but **not yet matched** (price > market). |
| `Executed`  | Matched at/under the market price; settlement + notification created. |
| `Cancelled` | Cancelled (sample data only).                    |

---

## 8. Running the load test

Demonstrates how heavy reporting load affects other requests in a
single-process deployment:

```bash
./load-test.sh http://localhost:5000
```

It hammers `/Reports/Daily` with concurrent requests while measuring
order-submission latency, then prints baseline vs. under-load medians.

---

## 9. Stopping the app

Stop the process with `Ctrl+C` (foreground) or:

```bash
pkill -f ElectricityTradingPlatform.dll
```

The market feed shuts down cleanly (logs "Market price feed stopped").

---

## 10. Resetting data

The SQLite store is `trading.db` in the project directory. Stop the app, then:

```bash
rm trading.db trading.db-wal trading.db-shm
./run.sh   # reseeds fresh sample data on next start
```
