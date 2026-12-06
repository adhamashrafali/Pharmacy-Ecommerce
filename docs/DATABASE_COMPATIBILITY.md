# Database compatibility and guarded migration

The current local EF model is the source of truth. DAL and MVC have been simplified together; BLL remains unimplemented. No live database inspection or migration has been performed. SimplifyPharmacyModel targets the local 20261203233110_init baseline. A differently deployed schema requires reconciliation; never reset migration history to force compatibility.

| Issue | Implemented contract |
| --- | --- |
| DB01 | Optional Order.CouponId. CouponUsage.OrderId is PK and sole Order FK, one-to-one. CouponId is an independent many-to-one Coupon FK. Composite alternate key/FK removed. Future BLL ensures coupon equality atomically. |
| DB02 | PendingReview=0, Preparing=1, OutForDelivery=2, Delivered=3, Cancelled=4, Returned=5. EF persists names as varchar(20), so no numeric status data rewrite is needed for the local baseline. |
| DB03 | All persisted image IDs are long. No Guid adapters. Prescription/request bytes remain owner/staff authorized. |
| DB04 | Multiple int CategoryIds, nullable int BrandId and MaxOrderQuantity. Null maximum means no product-specific cap. |
| DB05 | No ProductType/RequiresPrescription. Categories classify products. IsActive/IsAvailable remain; no inventory. |
| DB06 | Current items only. No InitialLines, duplicate originals, order ReviewNotes or LocationReviewed. Request review notes, supported timestamps/reasons and corrected shipping zone snapshots remain. |
| DB07 | Nullable required input coordinates, bounded and rounded to six decimals. DAL coordinates remain nonnullable decimal(9,6). Cairo is only the initial viewport. District/Landmark and schema lengths supported. |
| DB08 | Explicit Guid user relationships including request Reviewer/ReviewedBy/ReviewedRequests. Accidental ApplicationUserId reconciled then removed. |
| DB09 | SQL-view entities/mappings and HasTrigger removed. Migration explicitly drops two named views and locking triggers. ApplicationUser.DriverOrders remains a legitimate Orders navigation. |
| DB10 | Application Version columns/properties removed from Order/Cart/Product. Identity stamps remain. Future transactions, atomic state checks and unique constraints remain necessary. |
| DB11 | Lookup IDs int; product/order/address/image/coupon IDs long; users Guid; money decimal. Brand has one Name. |
| DB12 | ProductImage has Id, ProductId, ObjectKey and Product. Unfiltered unique ProductId enforces one optional image. Prescription/request images remain multiple. |

## Pricing

LineTotal = UnitPrice * Quantity. Subtotal = sum(lines). Total = Subtotal - CouponDiscount + DeliveryFee. Only Order has CouponDiscount. Monetary columns use decimal(18,2); computed LineTotal retains decimal(31,2), Total decimal(21,2). Unknown prescription/manual totals remain null until reviewed. Finalized orders without coupons use zero discount.

## Deployment procedure and unresolved checks

1. Back up and rehearse against a restored SQL Server database. Review sql/SimplificationPreflight.sql, the migration and generated SQL before applying. Preflight is read-only and targets the old baseline. The reviewable SimplifyPharmacyModel.sql script requires SQLCMD mode (:ON ERROR EXIT) and XACT_ABORT; never run it with an executor that continues after errors. Regenerating the EF script requires restoring these safety directives.
2. Compare actual migration history, schema, constraints, indexes and status storage. The local initial migration does not create named views/triggers or a status check constraint. Untracked objects must be reviewed separately.
3. Export duplicate product images and obtain the owner's explicit retention decision. Migration aborts on duplicates and never silently deletes images.
4. Reconcile nonzero historical removed discounts and verify historical totals. Migration aborts instead of silently changing completed sales.
5. Resolve conflicting/orphaned request reviewers. A shadow reviewer is copied only when ReviewedBy is null; conflicting nonnull values block migration.
6. Review dependencies on removed views/columns. Guards detect SQL expression dependencies; remaining constraints/indexes cause transactional DDL to fail rather than being silently discarded. Dynamic SQL, jobs, cross-database consumers and external reports require manual inspection.
7. Apply in a maintenance window with the normal EF transaction. Computed totals are dropped before discount columns, then recreated. Known obsolete triggers/views are explicitly dropped. Restrictive FKs preserve history.
8. Validate all data and workflows against SQL Server before production integration. No SQL Server rehearsal or live application of this migration has been performed here.

Down is intentionally unsupported: removed data and unknown SQL definitions cannot be fabricated, and new no-coupon orders cannot safely return to the old required-coupon schema. Rollback requires a verified backup.
