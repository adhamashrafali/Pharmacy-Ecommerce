# Backend integration entry point

See [current integration contract](docs/BACKEND_INTEGRATION.md), [workflows](docs/WORKFLOWS.md), [database compatibility](docs/DATABASE_COMPATIBILITY.md), [service contracts](docs/SERVICE_CONTRACTS.md), [mock inventory](docs/MOCK_DATA_INVENTORY.md), [roadmap](docs/BACKEND_IMPLEMENTATION_ROADMAP.md) and [Identity integration](Pharmacy.Web/IDENTITY.md).

DAL and MVC are simplified while preserving three tiers. BLL/persistence remain unimplemented. Migration is prepared, not applied. Earlier proposals for version DTOs, image Guid adapters, duplicate original-order lines and unsupported review flags are superseded by these contracts.
