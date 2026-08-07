# FACILITATOR-DEMO-SCRIPT — Decompose Pricing into a Microservice

Live walkthrough of five microservices advantages, in order. Each demo is a
literal run-this-then-say-this sequence. Follow the terminal numbers exactly.

All URLs assume ports 5000 (monolith), 5200 (Pricing A), 5201 (Pricing B).
Override in the commands if you chose different ports.

---

## 0. One-time build (before the session)

```bash
cd ElectricityTradingDecomposed/Monolith
dotnet build

cd ../PricingService.Api
dotnet build
```

Use a fresh monolith DB for the demo so results are predictable:

```bash
cd ElectricityTradingDecomposed/Monolith
rm -f trading.db trading.db-wal trading.db-shm
```

---

## Demo 1 — Fault isolation / graceful degradation

> What the room should see: the monolith keeps accepting orders with a
> fallback price when the Pricing service is down, and it says so in the log.

**Terminal 1 — start the Pricing service (A):**

```bash
cd ElectricityTradingDecomposed/PricingService.Api
ASPNETCORE_ENVIRONMENT=Development dotnet run --urls http://localhost:5200
```

**Terminal 2 — start the monolith with remote pricing on:**

```bash
cd ElectricityTradingDecomposed/Monolith
ASPNETCORE_ENVIRONMENT=Development Features__UseRemotePricing=true \
  dotnet run --urls http://localhost:5000
```

**Terminal 3 — confirm normal operation (populates the fallback cache):**

```bash
curl -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"trader":"Demo","commodity":"Intraday","volume":10,"price":50,"side":"Buy"}'
# expect 201 with "status":"Executed"
```

**Terminal 1 — stop the Pricing service (Ctrl+C).**

**Terminal 3 — submit another order while Pricing is down:**

```bash
curl -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"trader":"Demo","commodity":"Intraday","volume":10,"price":50,"side":"Buy"}'
# still 201 — the order is accepted
```

**Terminal 2 — show the fallback warning in the monolith log:**

```text
warn: ... RemotePriceProvider[0]
      Falling back to last known price for Intraday: 82.50
```

Say: **"The monolith did not go down. It served a last-known price and logged
it. That graceful degradation is the advantage."**
Then read **COSTS.md line 1**.

---

## Demo 2 — Independent deployability

> What the room should see: only the Pricing service is restarted; the
> monolith never stops serving during the restart.

Monolith is still running in Terminal 2, still on remote pricing.

**Terminal 3 — start hammering the monolith (leave it running):**

```bash
for i in $(seq 1 50); do
  curl -s -o /dev/null -X POST http://localhost:5000/api/orders \
    -H "Content-Type: application/json" \
    -d '{"trader":"Demo","commodity":"Base Load","volume":5,"price":40,"side":"Buy"}'
  echo "order $i: $?"
done
```

**Terminal 1 — restart only the Pricing service:**

```bash
# press Ctrl+C to stop, then:
cd ElectricityTradingDecomposed/PricingService.Api
ASPNETCORE_ENVIRONMENT=Development dotnet run --urls http://localhost:5200
```

**Terminal 3 — all 50 orders should have returned successfully while the
Pricing service was down and coming back up.** The monolith never stopped.

Say: **"We deployed a new version of one service and nothing else had to go
down. That is independent deployability."**
Then read **COSTS.md line 2**.

---

## Demo 3 — Blast radius containment (a stuck call doesn't hang the monolith)

> What the room should see: a downstream call that hangs for 5 seconds gets
> timed out and fallen back on, while the rest of the monolith keeps
> responding instantly.

Both services running (restart Pricing A in Terminal 1 if it isn't).

**Terminal 3 — arm the fault: make the NEXT price call hang 5 seconds:**

```bash
curl -X POST "http://localhost:5200/debug/simulate-hang?durationSeconds=5"
# expect {"simulated":true,...}
```

**Immediately (within ~5s) — submit an order; it should still succeed, after
the ~600ms timeout + one retry:**

```bash
curl -s -w "\nstatus=%{http_code} time=%{time_total}s\n" \
  -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"trader":"Demo","commodity":"Intraday","volume":10,"price":50,"side":"Buy"}'
# 201; completes in ~1.2s (two timed-out attempts) via fallback, NOT 5s+hang
```

**Still within the hang window — the Orders list page responds instantly
(because it never calls Pricing):**

```bash
time curl -s -o /dev/null http://localhost:5000/Orders
# completes in milliseconds
```

**Terminal 2 — the monolith logged the timeout, not a crash:**

```text
warn: ... RemotePriceProvider[0]
      Pricing service unreachable at http://localhost:5200 for Intraday: ...
      Falling back to last known price for Intraday: 82.50
```

Say: **"A service stuck for 5 seconds cost us about a second and a log line —
it did not hang or crash the monolith."**
Then read **COSTS.md line 3**.

> The `/debug/simulate-hang` endpoint is only mapped outside `Production`.

---

## Demo 4 — Independent scaling (two instances, round-robin)

> What the room should see: two Pricing instances serve requests, and the
> monolith spreads calls across both.

**Stop the monolith in Terminal 2 (Ctrl+C) and restart it pointing at BOTH
instances (keep it in Development so the per-instance log shows):**

```bash
cd ElectricityTradingDecomposed/Monolith
ASPNETCORE_ENVIRONMENT=Development \
  Features__UseRemotePricing=true \
  MarketDataFeed__InstanceUrls="http://localhost:5200,http://localhost:5201" \
  dotnet run --urls http://localhost:5000
```

**Terminal 1 — start instance A (already running) and instance B (its own DB
so the two don't contend for one SQLite file):**

```bash
cd ElectricityTradingDecomposed/PricingService.Api
ASPNETCORE_ENVIRONMENT=Development dotnet run --urls http://localhost:5200
# (new terminal)
ASPNETCORE_ENVIRONMENT=Development \
  ConnectionStrings__Default="Data Source=pricing-b.db" \
  dotnet run --urls http://localhost:5201
```

**Terminal 3 — confirm both are visible, then generate a burst of orders:**

```bash
curl http://localhost:5200/health   # port 5200
curl http://localhost:5201/health   # port 5201

for i in $(seq 1 20); do
  curl -s -o /dev/null -X POST http://localhost:5000/api/orders \
    -H "Content-Type: application/json" \
    -d '{"trader":"Demo","commodity":"Intraday","volume":5,"price":50,"side":"Buy"}'
done
```

**Terminal 2 — prove distribution: the monolith log shows both instances:**

```bash
grep "served by instance" <monolith log>
# expect a mix of "http://localhost:5200" and "http://localhost:5201"
```

Say: **"We scaled to two instances by editing one config value — no new
infrastructure — and the monolith is load-balancing across them, shown in the
log, not claimed."**
Then read **COSTS.md line 4**.

---

## Demo 5 — Independent monitoring granularity

> What the room should see: two separate `/health` endpoints, watchable side
> by side, each reflecting only its own service.

Keep the two Pricing instances + monolith running.

**Terminal 3 — run the side-by-side watcher for the monolith + both pricing
instances:**

```bash
cd ElectricityTradingDecomposed
./watch-health.sh http://localhost:5000 http://localhost:5200 http://localhost:5201
```

You see three columns updating each second: `MONOLITH`, `PRICING-1` (port
5200), `PRICING-2` (port 5201).

**Stop Pricing instance B (Ctrl+C on its terminal).**

Watch the `PRICING-2` column change to `DOWN` while `MONOLITH` and
`PRICING-1` stay `healthy`. Then restart B and watch it return.

Say: **"Each service reports its own health independently — we can see exactly
which one failed without it taking the others' status with it."**
Then read **COSTS.md line 5**.

---

## Cleanup

```bash
pkill -f "ElectricityTradingPlatform.dll" 2>/dev/null || true
pkill -f "PricingService.Api.dll" 2>/dev/null || true
```

## Ports reference

| Process              | URL                         |
| -------------------- | --------------------------- |
| Monolith             | http://localhost:5000       |
| Pricing instance A   | http://localhost:5200       |
| Pricing instance B   | http://localhost:5201       |
