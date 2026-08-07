# Test Cases — Pricing Microservice & Remote Integration

Manual / integration test cases for `PricingService.Api` and for the monolith
when it uses the remote provider. Each case lists prerequisites, the steps to
run, and the expected result.

> Assumed ports: monolith `5000`, Pricing instance A `5200`, instance B
> `5201`. Set `Features__UseRemotePricing=true` on the monolith for remote
> cases. Use `ASPNETCORE_ENVIRONMENT=Development` for the hang cases.

---

## A. PricingService.Api — standalone

### A1. Health reports its own DB and port
Prereq: one Pricing instance on 5200.

```bash
curl http://localhost:5200/health
```
Expected:
```json
{"status":"healthy","backingStore":"sqlite","port":5200}
```
Also start a second instance on 5201 and confirm the response reports
`"port":5201`. → **Pass criteria:** each instance reports its own port.

### A2. Get current price — existing commodity
```bash
curl http://localhost:5200/prices/Intraday
```
Expected: `200` with `commodity`, `currentPrice`, `updatedAtUtc`, and
`currentPrice > 0`.

### A3. Get price — unknown commodity
```bash
curl http://localhost:5200/prices/Not-A-Commodity
```
Expected: `404 Not Found`.

### A4. Feed updates prices over time
```bash
curl -s http://localhost:5200/prices/Base%20Load | python3 -c "import sys,json;print(json.load(sys.stdin)['currentPrice'])"
sleep 7
# repeat — value should have changed (random walk)
```
Expected: value differs between reads (price ticks every ~5s).

### A5. Health reflects DB connectivity
Break the DB by pointing the instance at an unwritable path and restarting, or
otherwise make `CanConnectAsync` fail. Expected: `/health` returns `503` with
`"status":"degraded"`. Restore and expect `healthy`.

---

## B. Fault-injection endpoint (hang)

### B1. Endpoint exists outside Production
Prereq: instance running with `ASPNETCORE_ENVIRONMENT=Development`.
```bash
curl -X POST "http://localhost:5200/debug/simulate-hang?durationSeconds=3"
```
Expected: `{"simulated":true,"nextPriceCallHangsForSeconds":3}`.

### B2. Next price call hangs, then recovers
```bash
curl -X POST "http://localhost:5200/debug/simulate-hang?durationSeconds=3" >/dev/null
time curl http://localhost:5200/prices/Intraday
```
Expected: first call takes ~3s. A second call (hang consumed) returns
immediately.

### B3. Endpoint is not available in Production
Start the instance with `ASPNETCORE_ENVIRONMENT=Production`.
```bash
curl -X POST "http://localhost:5200/debug/simulate-hang?durationSeconds=3"
```
Expected: `404`. → **Pass criteria:** fault injection cannot ship to
Production.

---

## C. Remote provider — round-robin & distribution

### C1. Two instances, round-robin distribution
Prereq: monolith on 5000 with `MarketDataFeed__InstanceUrls="http://localhost:5200,http://localhost:5201"`, two Pricing instances running, monolith log written to a file (Development so Debug logs show).

```bash
for i in $(seq 1 10); do
  curl -s -o /dev/null -X POST http://localhost:5000/api/orders \
    -H "Content-Type: application/json" \
    -d '{"trader":"TC","commodity":"Intraday","volume":5,"price":50,"side":"Buy"}'
done
grep -oE "served by instance [^ ]+" <monolith.log> | sort | uniq -c
```
Expected: requests are spread across `...:5200` and `...:5201` (roughly even),
proving round-robin load distribution.

### C2. Single URL behaves like a fixed target
Set `MarketDataFeed__InstanceUrls="http://localhost:5200"` and repeat C1.
Expected: **all** "served by instance" lines point at `...:5200`.

---

## D. Fault isolation & fallback

### D1. Order succeeds when Pricing is down (last-known price)
Prereq: monolith on remote pricing, instance A up.
1. Submit one order successfully (populates the last-known cache):
   ```bash
   curl -s -X POST http://localhost:5000/api/orders -H "Content-Type: application/json" \
     -d '{"trader":"TC","commodity":"Intraday","volume":10,"price":50,"side":"Buy"}'
   # 201
   ```
2. Stop instance A.
3. Submit again:
   ```bash
   curl -s -X POST http://localhost:5000/api/orders -H "Content-Type: application/json" \
     -d '{"trader":"TC","commodity":"Intraday","volume":10,"price":50,"side":"Buy"}'
   ```
Expected: `201` (order accepted) **and** the monolith logs
`Falling back to last known price for Intraday: <number>`.

### D2. Order succeeds with baseline when no price is ever known
Prereq: monolith freshly restarted on remote pricing, Pricing **down** (no
successful call yet), fresh DB.
```bash
curl -s -X POST http://localhost:5000/api/orders -H "Content-Type: application/json" \
  -d '{"trader":"TC","commodity":"Intraday","volume":10,"price":50,"side":"Buy"}'
```
Expected: `201`, monolith logs
`Falling back to baseline price for Intraday: <BaselinePrice>`.

### D3. No crash on non-success response
Stop instance A, then start a dummy that returns `500` (or use any dead URL in
`InstanceUrls`). Submit an order. Expected: order still succeeds via fallback;
monolith logs the `{Status}` warning. No unhandled exception in the monolith
log.

---

## E. Timeout / blast-radius containment

### E1. A hung pricing call does not hang the monolith
Prereq: monolith + one instance (Development), `RequestTimeoutMs=600` (default).
```bash
curl -X POST "http://localhost:5200/debug/simulate-hang?durationSeconds=8" >/dev/null
curl -s -w "http=%{http_code} time=%{time_total}s\n" -o /dev/null \
  -X POST http://localhost:5000/api/orders -H "Content-Type: application/json" \
  -d '{"trader":"TC","commodity":"Base Load","volume":5,"price":40,"side":"Buy"}'
```
Expected: completes well under 8s (≈ timeout + one retry ≈ 1.2s), `201`, and
the monolith logs the unreachable/timeout warning. → **Pass criteria:** the 8s
hang is bounded by the configured timeout.

### E2. Other endpoints stay fast during a hang
While a hang is armed (see E1), immediately:
```bash
curl -s -w "Orders page time=%{time_total}s\n" -o /dev/null http://localhost:5000/Orders
```
Expected: completes in milliseconds (the Orders list never calls Pricing).

### E3. Timeout value is honored
Set `MarketDataFeed__RequestTimeoutMs=300`, arm a 5s hang, submit an order.
Expected: completes in ≈ 0.6s (two 300ms attempts). Lowering the value makes
the failure quicker; a too-high value would make it slower (see `COSTS.md`).

---

## F. Feature flag

### F1. `UseRemotePricing=false` → in-process prices
Prereq: monolith on `5000` without the flag (default).
```bash
curl -s -X POST http://localhost:5000/api/orders -H "Content-Type: application/json" \
  -d '{"trader":"TC","commodity":"Intraday","volume":10,"price":50,"side":"Buy"}'
```
Expected: order succeeds using the monolith's **own** store; no HTTP to a
Pricing instance (monolith log shows no "served by instance" lines).

### F2. Flag flip needs no rebuild
Stop the monolith, restart it with `Features__UseRemotePricing=true`, and
confirm remote pricing is used (F/C behaviors). Flip back to `false` and
confirm in-process. No source change or rebuild required between runs.

---

## G. Independent monitoring (side-by-side)

### G1. watch-health shows all services
With monolith + two Pricing instances running:
```bash
../ElectricityTradingDecomposed/watch-health.sh http://localhost:5000 http://localhost:5200 http://localhost:5201
```
Expected: three columns update each second, all `healthy`, with Pricing
columns showing their distinct ports.

### G2. One instance failing does not affect others
Stop instance B. Expected: only the `PRICING-2` column shows
`DOWN (unreachable)`; `MONOLITH` and `PRICING-1` stay `healthy`. Restart B and
watch it recover.

---

## H. Independent deployability

### H1. Restarting Pricing does not interrupt the monolith
While a loop submits orders to the monolith (see D1 loop), stop and restart the
Pricing instance. Expected: every order returns successfully; the monolith
never stops serving. No rebuild of the monolith.

---

## Notes on running these

- Use a fresh monolith DB (`rm ../ElectricityTradingDecomposed/Monolith/trading.db*`)
  between cases that depend on a clean cache, notably D1 vs D2.
- Capture the monolith log to a file (`... dotnet run ... > /tmp/monolith.log 2>&1`)
  so fallback/timeout/distribution lines are greppable.
- Ports and `InstanceUrls` must match whatever you actually run; the cases
  above assume 5000/5200/5201.
