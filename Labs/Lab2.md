# Lab 2 — Understand the microservice application

> Goal: extract the **Pricing** module (identified in Lab 1 as the clean
> service boundary) into a standalone `PricingService.Api`, then run the
> monolith against it and observe the advantages of the microservice: fault
> isolation, independent deployability, blast-radius containment, independent
> scaling, and independent monitoring.

## The Strangler Fig pattern

> The **Strangler Fig** pattern decomposes a monolith *incrementally*: instead
> of a big-bang rewrite, you peel off one capability at a time into its own
> service, leaving the rest of the monolith intact. Over time the microservices
> "strangle" the monolith, replacing it piece by piece.

In this lab the **Pricing** module has been extracted from the monolith into
`PricingService.Api`. The monolith is unchanged except for a thin seam — it now
sources prices through an `IPriceProvider` interface that can either read
locally (`InProcessPriceProvider`) or call the new service over HTTP
(`RemotePriceProvider`). That is the strangler in action: the old behavior
still exists, but the new service gradually takes it over via a feature flag.

> Project layout:
> - `ElectricityTradingDecomposed/Monolith/` — the monolith, now with the
>   pricing seam (`IPriceProvider`) and the `Features:UseRemotePricing` flag.
> - `ElectricityTradingDecomposed/PricingService.Api/` — the extracted Pricing
>   microservice, with its **own** database `pricing.db`.

---

## Part 1 — Implement / run the Pricing microservice

The microservice is independent of the monolith: it has its own `Program.cs`,
its own `pricing.db`, and its own background feed.

**Step 1.** Open a terminal and build + run the Pricing service:

```bash
cd ElectricityTradingDecomposed/PricingService.Api
dotnet build
ASPNETCORE_ENVIRONMENT=Development dotnet run --urls http://localhost:5200
```

**Step 2.** In a second terminal, confirm it is healthy and serving prices:

```bash
curl http://localhost:5200/health
curl http://localhost:5200/prices/Intraday
```

Expected: `/health` returns `{"status":"healthy","backingStore":"sqlite","port":5200}`
(its own port), and `/prices/Intraday` returns a commodity, `currentPrice`,
and `updatedAtUtc`.

**Step 3.** Confirm it ticks independently (own DB, own feed):

```
Open the sqlite file a refresh every 5s, it should update the values.
```

Expected: the two values differ (the feed drifts every ~5s).

---

## Part 2 — Run the monolith with the remote flag

The monolith chooses its price source through the `Features:UseRemotePricing`
feature flag. Setting it `true` makes the monolith fetch every price from the
Pricing service over HTTP instead of its own store.

**Step 1.** In a third terminal, start the monolith on remote pricing:

```bash
cd ElectricityTradingDecomposed/Monolith
ASPNETCORE_ENVIRONMENT=Development Features__UseRemotePricing=true \
  dotnet run --urls http://localhost:5000
```

**Step 2.** Confirm the monolith now takes prices from the Pricing API:

```bash
Go to the UI reports page, scroll to the bottom, compare the current prices with the DB of the API.
```

**Observe** the monolith's server console: you should see
`GET http://localhost:5200/prices/Intraday` — the monolith is calling the
microservice. The **Current prices** table at `/Reports/Daily` also shows the
**Source** column (`http://localhost:5200`).

> **Contrast with Lab 1:** in the monolith the price came from its own local
> table. Now it comes from a separate process over HTTP.

---

## Part 3 — Test the advantages of the microservice

### Advantages 
 - 1. Fault isolation (graceful degradation)
 - 2. Independent deployability
 - 3. Blast-radius containment

1. With the Pricing service running, submit an order (this populates the
   monolith's last-known-price cache).
2. **Stop** the Pricing service (Ctrl+C on its terminal).
3. Submit another order:

```bash
curl -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"trader":"Demo","commodity":"Intraday","volume":10,"price":50,"side":"Buy"}'
```

Expected: the order **still succeeds** (`201`). The monolith did not
go down.

**Observation — the monolith is resilient** to the pricing service being
unavailable; it degrades to a last-known price rather than failing.

### Advantage 4 —  - Independent scaling (two pricing instances, round-robin)

1. Restart the monolith pointing at **two** instances:

```bash
cd ElectricityTradingDecomposed/Monolith
ASPNETCORE_ENVIRONMENT=Development \
  Features__UseRemotePricing=true \
  MarketDataFeed__InstanceUrls="http://localhost:5200,http://localhost:5201" \
  dotnet run --urls http://localhost:5000
```

2. Start instance A (5200) and instance B (5201) — B gets its **own** DB so the
   two don't contend for one SQLite file:

```bash
# Terminal: Pricing A
cd ElectricityTradingDecomposed/PricingService.Api
ASPNETCORE_ENVIRONMENT=Development dotnet run --urls http://localhost:5200

# New terminal: Pricing B
cd ElectricityTradingDecomposed/PricingService.Api
ASPNETCORE_ENVIRONMENT=Development \
  ConnectionStrings__Default="Data Source=pricing-b.db" \
  dotnet run --urls http://localhost:5201
```

3. Generate a burst of orders:

```bash
for i in $(seq 1 20); do
  curl -s -o /dev/null -X POST http://localhost:5000/api/orders \
    -H "Content-Type: application/json" \
    -d '{"trader":"Demo","commodity":"Intraday","volume":5,"price":50,"side":"Buy"}'
done
```

4. **Prove the distribution** — check the monolith log for a mix of both
   instances.

Expected: a mix of `http://localhost:5200` and `http://localhost:5201` — the
monolith round-robins calls across the two instances. You scaled pricing
capacity by editing one config value; no new infrastructure.

### Advantage 5 — Independent monitoring

With the monolith + both Pricing instances running, watch all `/health`
endpoints side by side:

```bash
cd ElectricityTradingDecomposed
./watch-health.sh http://localhost:5000 http://localhost:5200 http://localhost:5201
```

Expected: three columns update every second: `MONOLITH`, `PRICING-1` (5200),
`PRICING-2` (5201). Stop instance B and watch only the `PRICING-2` column turn
`DOWN` while the others stay `healthy`. Each service reports its own health
independently.

---

## Part 4 — Cleanup

```bash
Stop all processed and Exit all the terminals
```

## Ports reference

| Process            | URL                   |
| ------------------ | --------------------- |
| Monolith           | http://localhost:5000 |
| Pricing instance A | http://localhost:5200 |
| Pricing instance B | http://localhost:5201 |

## Summary questions

1. What is the Strangler Fig pattern?
2. List the five microservice advantages demonstrated and the evidence you saw for each.
3. How did the monolith stay up when the Pricing service was down or hung?
