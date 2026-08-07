# Differences & Behavior — Monolith vs Decomposed

This document compares the **original modular monolith**
(`ElectricityTradingPlatform`) with the **decomposed version**
(`ElectricityTradingDecomposed/`), where the Pricing module was extracted into
a standalone microservice (`PricingService.Api`).

> Scope: only Pricing was extracted. Settlement, Notifications, and Reporting
> are identical in both versions — they still read/write the monolith's shared
> tables directly.

---

## 1. Project / deployment layout

| Aspect          | Monolith (`ElectricityTradingPlatform`) | Decomposed (`ElectricityTradingDecomposed`) |
| --------------- | --------------------------------------- | ------------------------------------------- |
| Projects        | 1 (`ElectricityTradingPlatform`)        | 2: `Monolith/` + `PricingService.Api/`       |
| Deployables     | 1 process                               | 2 processes (optionally 3+ pricing)         |
| Databases       | 1 file, `trading.db` (all 5 modules)    | `trading.db` (monolith) + `pricing.db` (Pricing service) |
| Run            | `./run.sh` (one terminal)               | monolith + one or more Pricing instances (multiple terminals) |

---

## 2. How the Orders module gets a price

**Monolith (original):**
`OrderService` depends directly on `PricingService`, which reads the price from
the monolith's own `MarketPrices` table (updated by its in-process background
feed). One process, one database, no network.

**Decomposed:**
`OrderService` depends only on the `IPriceProvider` interface. Two
implementations:

- `InProcessPriceProvider` — reads the local store (the fallback / default).
- `RemotePriceProvider` — calls one or more `PricingService.Api` instances
  over HTTP, round-robining across them.

The active one is chosen by the `Features:UseRemotePricing` flag.

### 2.1 Code: the internal DB read becomes an HTTP request

The one change that turns an internal function call into a network call is the
switch in **which `IPriceProvider`** is registered — the call site in
`OrderService` is unchanged.

**Call site (identical in both modes) — `Modules/Orders/OrderService.cs`:**
`OrderService` depends only on the interface, never on a concrete source:

```csharp
private readonly IPriceProvider _pricing;

// Pricing the order reaches the configured price source (in-process or remote).
var market = await _pricing.GetCurrentPriceAsync(commodity, ct);
```

**Before — local (internal function / DB read):**
`InProcessPriceProvider` calls the in-process `PricingService`, which reads the
monolith's own `MarketPrices` table. No network.

```csharp
// Modules/Pricing/InProcessPriceProvider.cs
public sealed class InProcessPriceProvider : IPriceProvider
{
    private readonly PricingService _pricing;

    public async Task<PriceQuote?> GetCurrentPriceAsync(string commodity, CancellationToken ct)
    {
        var price = await _pricing.GetCurrentPriceAsync(commodity);   // same-process call
        return price is null
            ? null
            : new PriceQuote(price.Commodity, price.CurrentPrice, price.UpdatedAtUtc);
    }
}

// Modules/Pricing/PricingService.cs — the actual DB read (internal function)
public async Task<MarketPrice?> GetCurrentPriceAsync(string commodity)
{
    return await _db.MarketPrices.AsNoTracking()
        .FirstOrDefaultAsync(p => p.Commodity == commodity);          // local SQL
}
```

**After — remote (HTTP request):**
`RemotePriceProvider` implements the *same* interface but issues an HTTP
`GET /prices/{commodity}` to a Pricing service instance instead of a DB read.

```csharp
// Modules/Pricing/RemotePriceProvider.cs
public async Task<PriceQuote?> GetCurrentPriceAsync(string commodity, CancellationToken ct)
{
    var http = _httpFactory.CreateClient("pricing");
    for (var attempt = 0; attempt <= 1; attempt++)          // retry once
    {
        var baseUrl = _pool.Next();                         // round-robin instance
        using var response = await http.GetAsync(
            $"{baseUrl}/prices/{Uri.EscapeDataString(commodity)}", ct);   // HTTP request
        if (response.IsSuccessStatusCode)
        {
            var quote = await response.Content.ReadFromJsonAsync<PriceQuote>(ct);
            ...
        }
    }
    // fall back to last-known / baseline ...
}
```

**What selects one or the other — `Program.cs`:**
```csharp
var useRemotePricing = configuration.GetValue<bool>("Features:UseRemotePricing", false);
if (useRemotePricing)
{
    // ...
    builder.Services.AddSingleton<IPriceProvider, RemotePriceProvider>(); // HTTP
}
else
{
    builder.Services.AddScoped<IPriceProvider, InProcessPriceProvider>(); // local DB
}
```

> **Key takeaway:** the caller (`OrderService`) does not change at all. Swapping
> the internal DB read for an HTTP request is a single registration decision
> behind the `IPriceProvider` boundary — this is the seam that makes the
> Strangler Fig / decomposition possible without touching order logic.

---

## 3. Configuration differences

| Setting                          | Monolith | Decomposed                         |
| -------------------------------- | -------- | ---------------------------------- |
| `Features:UseRemotePricing`      | —        | `false` default; `true` = remote   |
| `MarketDataFeed:InstanceUrls`    | —        | comma-separated pricing base URLs  |
| `MarketDataFeed:RequestTimeoutMs`| —        | hot-path timeout + one retry       |
| `MarketDataFeed:BaselinePrice`   | yes      | yes (monolith) + own in Pricing    |
| `MarketDataFeed:TickIntervalSeconds` | yes  | yes (both)                         |

Env-var override form uses `__` (e.g. `Features__UseRemotePricing=true`,
`MarketDataFeed__InstanceUrls=...`).

---

## 4. Behavioral differences (what you observe)

### 4.1 Normal operation
Both versions accept and execute orders identically. The match rule is
unchanged: an order executes when `order price <= current market price`.

### 4.2 Pricing service down
- **Monolith:** pricing is local, so there is no separate service to lose.
  If no price row exists, `GetCurrentPriceAsync` returns `null` and the order
  stays `Submitted` (it does not crash).
- **Decomposed (remote):** order submission **still succeeds**. After the
  timeout + one retry, `RemotePriceProvider` logs a warning and falls back to
  the last-known price (or the baseline if none is known yet). This is the
  fault-isolation behavior.

### 4.3 A stuck / hung price call
- **Monolith:** N/A (no remote call).
- **Decomposed (remote):** the short `RequestTimeoutMs` (default 600 ms) cuts a
  hung call off. One retry, then fallback. Other requests (e.g. the Orders
  list page) are unaffected because the work is async and the failure is
  contained to the price call.

### 4.4 Deploying a new Pricing version
- **Monolith:** any pricing change means redeploying the whole monolith.
- **Decomposed:** only `PricingService.Api` is restarted. The monolith never
  stops serving.

### 4.5 Scaling pricing capacity
- **Monolith:** cannot scale pricing independently.
- **Decomposed:** add another base URL to `MarketDataFeed:InstanceUrls` and
  start another instance. The monolith round-robins calls across them.

### 4.6 Health monitoring
- **Monolith:** one `/health` endpoint.
- **Decomposed:** the monolith's `/health` **plus** each Pricing instance's
  `/health`, which reports its own DB connectivity and its own port.

### 4.7 State / fallback cache
- **Monolith:** no in-memory price cache (single source of truth is the DB).
- **Decomposed (remote):** `RemotePriceProvider` keeps a small in-memory
  *last-known-price* cache per commodity, used only for fallback. This is a
  deliberate, documented exception to the "no static system-of-record state"
  rule — it is never the source of truth, only a degradation aid. It is
  registered as a singleton so it survives across requests.

---

## 5. What is intentionally the same

- Business logic of Orders, Settlement, Notifications, Reporting.
- The five-module folder structure and shared `TradingPlatformDbContext`
  (the *deliberately coupled* shared-database behavior is preserved, unchanged).
- The match/execute rule, seed data, page routes, and the `load-test.sh`
  behavior of the monolith.
- Twelve-factor baseline: `IOptions<T>` config, `ILogger<T>`, no `#if DEBUG`,
  cancellation-token-respecting background service, real `/health`.

---

## 6. Honest costs (see `../ElectricityTradingDecomposed/COSTS.md`)

The extraction adds: a second process to run/monitor, a timeout value to
choose correctly, a brand-new fallback path, a round-robin instance list to
keep in sync, and two `/health` endpoints to alert on.
