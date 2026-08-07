# Common Documentation

Shared reference at the `microservices/` level for **both** the original
monolith (`ElectricityTradingPlatform/`) and the decomposed platform
(`ElectricityTradingDecomposed/`): the Pricing microservice extraction, how the
two behave, and how to test the microservice.

- [`differences-and-behavior.md`](differences-and-behavior.md) — side-by-side
  comparison of the original monolith and the decomposed version, and what you
  observe in normal operation, failure, deployment, scaling, and monitoring.
- [`test-cases.md`](test-cases.md) — runnable manual/integration test cases
  for `PricingService.Api` and the remote-provider integration: health,
  prices, fault injection, round-robin, fault isolation, timeouts, the feature
  flag, side-by-side health, and independent deployability.

The decomposed projects live under `ElectricityTradingDecomposed/`
(`Monolith/` + `PricingService.Api/`); the original monolith is untouched at
`ElectricityTradingPlatform/`.

