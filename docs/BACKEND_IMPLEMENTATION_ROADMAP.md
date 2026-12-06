# Backend implementation roadmap

1. Rehearse preflight/migration on restored SQL Server. Resolve duplicate images, historical discounts, reviewer conflicts and SQL dependencies explicitly. Reconcile migration baseline differences.
2. Connect existing Identity stores/managers, exactly one role, Customer-only signup, active sessions and ownership.
3. Implement catalog/reference/address/cart/wishlist services using SERVICE_CONTRACTS.md, keeping many categories, nullable brand/max, one product image and mandatory location.
4. Implement transactional three-type checkout, private storage, snapshots, idempotency, optional coupons and Manual parent ownership.
5. Implement shared quote/save/approve/reject, consent, current prices, policies, duplicate merging and preparation locking. Persist only supported review/reason/timestamp fields.
6. Implement atomic assignment/completion, terminal protection and Delivered-only sales from Orders queries.
7. Verify authorization, concurrency, coupon limits, idempotency, migration data, real uploads and RTL/LTR workflows against SQL Server. Define clinical eligibility before production.

Current work prepares model, UI and documentation only; no real backend persistence, external messaging or database deployment is implemented.
