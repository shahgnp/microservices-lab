# Common Documentation

Shared reference at the `microservices/` level for **both** the original
monolith (`ElectricityTradingPlatform/`) and the decomposed platform
(`ElectricityTradingDecomposed/`): the Pricing microservice extraction, how the
two behave, and how to test the microservice.

- [`differences-and-behavior.md`] — side-by-side
  comparison of the original monolith and the decomposed version, and what you
  observe in normal operation, failure, deployment, scaling, and monitoring.
  
- [`Lab1.md`] — Run the monolith application, understand the service boundary.

- [`Lab2.md`] — Breakdown the monolith into two applications and validate it's functionalities.

The decomposed projects live under `ElectricityTradingDecomposed/`
(`Monolith/` + `PricingService.Api/`); the original monolith is untouched at
`ElectricityTradingPlatform/`.

## Prerequisites

- .NET 10 SDK installed (`dotnet --version`).
- Project location: `microservices/ElectricityTradingPlatform/`.
- Everything assumes the default URL `http://localhost:5000`.
- Install SQLite viewer extension in the VScode [https://marketplace.visualstudio.com/items?itemName=qwtel.sqlite-viewer](https://marketplace.visualstudio.com/items?itemName=qwtel.sqlite-viewer)

## Canva Slides
[https://canva.link/rag0vl6d5t4hq73](https://canva.link/rag0vl6d5t4hq73)