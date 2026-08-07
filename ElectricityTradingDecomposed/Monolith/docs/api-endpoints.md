# API Endpoints

The platform exposes a small **minimal-API** surface for orders plus a health
check, alongside the Razor Pages UI. All API responses are JSON. Enum values
(`Side`, `Status`) are serialized as strings.

Base URL: `http://localhost:5000` by default (override with `ASPNETCORE_URLS`).

---

## `GET /health`

Health check that reflects the real state of the backing store.

**Responses**

- `200 OK`
  ```json
  { "status": "healthy", "backingStore": "sqlite" }
  ```
- `503 Service Unavailable` when the SQLite database is unreachable:
  ```json
  { "status": "degraded", "backingStore": "sqlite" }
  ```

---

## `GET /api/orders`

Lists orders currently in the `Submitted` state, newest first.

**Response** — `200 OK` with an array of order objects:

```json
[
  {
    "id": 35,
    "trader": "Aurora Energy",
    "commodity": "Intraday",
    "volume": 100.0,
    "price": 99.0,
    "side": "Sell",
    "status": "Submitted",
    "submittedAtUtc": "2026-08-06T07:13:35.9634015Z",
    "executedAtUtc": null,
    "notificationSent": true,
    "value": 9900.0
  }
]
```

---

## `POST /api/orders`

Creates and submits a new order. Validation and the matching rule run
server-side.

**Request body**

```json
{
  "trader": "Aurora Energy",
  "commodity": "Intraday",
  "volume": 50.0,
  "price": 99.0,
  "side": "Sell"
}
```

| Field      | Type    | Required | Notes                                   |
| ---------- | ------- | -------- | --------------------------------------- |
| `trader`   | string  | yes      | Trader name                             |
| `commodity`| string  | yes      | e.g. `Day-Ahead Peak`, `Base Load`, `Intraday`, `Renewable Offtake` |
| `volume`   | number  | yes      | MW, `> 0`                               |
| `price`    | number  | yes      | EUR/MWh, `> 0`                          |
| `side`     | string  | yes      | `Buy` or `Sell`                         |

**Responses**

- `201 Created` — returns the created order with a `Location` header pointing
  at `/orders/{id}`:
  ```json
  {
    "id": 36,
    "trader": "Aurora Energy",
    "commodity": "Intraday",
    "volume": 50.0,
    "price": 99.0,
    "side": "Sell",
    "status": "Executed",
    "submittedAtUtc": "2026-08-06T07:14:13.2277754Z",
    "executedAtUtc": "2026-08-06T07:14:13.2277754Z",
    "notificationSent": true,
    "value": 4950.0
  }
  ```
  > `status` is `Executed` when the order meets the match rule, otherwise
  > `Submitted`.
- `400 Validation Problem` — when the order value exceeds the configured
  trading limit, or required/range validation fails:
  ```json
  {
    "errors": {
      "order": [ "Order value exceeds the configured trading limit." ]
    }
  }
  ```

---

## Razor Pages (HTML)

The UI pages (not JSON APIs):

| Path                       | Purpose                          |
| -------------------------- | -------------------------------- |
| `/`                        | Dashboard                        |
| `/Orders`                  | Order list (all non-draft)       |
| `/Orders/Create`           | New order form                   |
| `/Orders/Details/{id}`     | Order details + settlements      |
| `/Settlements`             | Settlement list                  |
| `/Settlements/Details/{id}`| Settlement details               |
| `/Notifications`           | Notification list                |
| `/Reports/Daily`           | Daily trading report             |

---

## Example with curl

```bash
# health
curl http://localhost:5000/health

# list submitted orders
curl http://localhost:5000/api/orders

# create an order
curl -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"trader":"Aurora Energy","commodity":"Intraday","volume":50,"price":99.0,"side":"Sell"}'
```
