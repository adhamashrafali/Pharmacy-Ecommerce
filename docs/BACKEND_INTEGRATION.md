# Backend integration

## Current boundary

DAL and MVC compatibility have been refactored; Pharmacy.BLL still has no real business/persistence implementation. MockPharmacy/IPharmacyUiService, DevelopmentUiStore, DevelopmentOrderWorkflows, DevelopmentUiImages and DevelopmentAccounts are integration seams. Development-only services remain gated by environment. Registered DbContext does not make UI operations persistent. Authentication is unchanged; see ../Pharmacy.Web/IDENTITY.md.

The default MVC storefront and staff Areas retain the existing design, shared editor, RTL/LTR and Leaflet component. Read SERVICE_CONTRACTS.md for field mapping and WORKFLOWS.md for behavior.

## Required backend work

- Replace mock adapters with BLL services over current DAL. Derive ownership from authenticated Guid claims and enforce it for addresses, carts, wishlist, orders and requests.
- Connect Identity managers/stores/token delivery. Exactly one role per user; public registration Customer-only. Identity membership tables do not enforce one role automatically. Disable historical accounts rather than delete.
- Atomically validate and mutate transitions: approve PendingReview -> Preparing; active driver assignment plus OutForDelivery; Admin/Pharmacist/assigned Driver confirmation -> Delivered/Returned. Protect terminal states. Customer cancellation stops at preparation; Admin requires a reason.
- Review current OrderItems in every order type with consent for additions, changes/removal/replacements, merged quantities, nullable maxima and current prices/availability. Lock values at preparation. No duplicate originals or staff cart.
- Validate/private-store prescription and request images; image IDs long, one optional product image. Demo magic-byte/size checks are not production image decoding, scanning or storage. Define clinical dispensing eligibility before production without inventing removed product fields.
- Validate mandatory coordinates/address lengths and capture shipping/zone snapshots. Staff correct supported ZoneId/snapshot fields; no LocationReviewed or invented zone-state enum.
- Calculate server prices, coupon and fee; only order coupon discounts. Preserve unknown totals. Check order/usage coupon agreement and usage limits transactionally; reserve/use/release exactly once.
- Preserve unique CheckoutKey/line/default-address constraints and transactions. No application row versions. Per-order mock locks are not database or multi-server concurrency protection.
- Query Orders directly for driver queues, customer counts and Delivered-only sales. Do not restore removed SQL views/triggers, history, audit logs, manufacturers, inventory, product discounts or online payment.

## Migration and deployment

Read DATABASE_COMPATIBILITY.md and sql/SimplificationPreflight.sql. The migration guards multiple images, historical nonzero removed discounts, conflicting/orphaned reviewers and dependent SQL objects; computed-column changes are ordered safely. No live database has been changed. Rehearse against a restored SQL Server copy and reconcile differences from the init baseline before deployment.

## Verification

Stop previews before building. Node tests cover maps, uploads and delivery confirmation. HTTP smoke suites cover storefront, Identity, all ordering paths, both staff editors and delivery roles. Use a fresh Development process for repeated seeded Identity tests. These verify mock behavior, not actual SQL persistence, production token delivery or database race guarantees.


## Documentation precedence

The November planning Word documents (Project Planning & Management.docx and Requirements Gathering.docx) are historical planning inputs. Their two-attempt delivery, notification/COD-ledger and older status descriptions are superseded by WORKFLOWS.md and the current DAL; they do not authorize new features. Current implementation contracts are the Markdown documents in this directory. See VERIFICATION.md for this revision's test results and limitations.
