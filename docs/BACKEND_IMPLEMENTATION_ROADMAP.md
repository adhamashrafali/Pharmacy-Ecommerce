# Backend implementation roadmap

1. Rehearse preflight/migration on restored SQL Server. Resolve duplicate images, historical discounts, reviewer conflicts and SQL dependencies explicitly. Reconcile migration baseline differences.
2. Connect existing Identity stores/managers, exactly one role, Customer-only signup, active sessions and ownership.
3. Implement catalog/reference/address/cart/wishlist services using SERVICE_CONTRACTS.md, keeping many categories, nullable brand/max, one product image and mandatory location.
4. Implemented transactional checkout, shipping snapshots, idempotency, optional coupons and private prescription uploads. The standalone product-request flow remains separately owned.
5. Implemented the shared quote, save, approve and reject actions with consent validation, current prices, unavailable-product policies, duplicate merging and preparation locking.
6. Implement atomic assignment/completion, terminal protection and Delivered-only sales from Orders queries.
7. Verify authorization, concurrency, coupon limits, idempotency, migration data, real uploads and RTL/LTR workflows against SQL Server. Define clinical eligibility before production.

See [Backend integration](BACKEND_INTEGRATION.md) for the implemented order flows, remaining deployment work and verification commands.
