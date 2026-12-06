# Frontend-to-BLL service contracts

These are proposals for integration, not implemented BLL services. Replace development adapters through DI; do not promote mock persistence or authentication to production.

## Types and mapping

Use int for Brand/Category/DeliveryZone, long for Product/Order/Address/Coupon and all persisted images, Guid for ApplicationUser and CheckoutKey. CartItem/WishlistItem use customer/product composite keys. Private image lookup authorizes customer ownership or Admin/Pharmacist before retrieving ObjectKey; never treat keys as arbitrary client-supplied paths.

Product input: NameAr/NameEn200, descriptions unbounded as mapped, decimal Price, List<int> CategoryIds, int? BrandId, int? MaxOrderQuantity, IsActive/IsAvailable and one optional image upload/removal. Null maximum is unlimited by product policy. Brand has one Name200. Categories have bilingual names200; zones bilingual names150. Image ObjectKey512; output product image is optional single, prescription/request images are lists.

Address input: Label80, Governorate100, City100, District100, Street200, BuildingNumber30, Floor20, Apartment30, Landmark200, Directions500, ZoneId int, IsDefault. Nullable decimal Latitude/Longitude are Required and range-validated; round to six decimals after validation. Derive CustomerId from claims. ShippingName200, ShippingPhone16; shipping address lengths match Address and zone names150. Copy snapshots so later address/catalog edits do not rewrite orders.

Coupon input: Code50, Description500, actual DiscountType, DiscountValue decimal(18,2), UTC validity, MinimumSubtotal, MaximumDiscount, usage limits and activity. CouponVm uses Value/MinimumSubtotal/MaximumDiscount/GlobalLimit/LimitPerCustomer; map to corresponding entity properties explicitly. CouponUsage.State is a string with Reserved/Used/Released values, not a fabricated DAL enum.

Review command: long orderId, current product/quantity/replacement reason rows, int ZoneId, RemoveCoupon, CustomerConsentConfirmed and optional RequestReviewNotes1000. OriginalProductId identifies a current row for policy validation, not a persisted original-order copy. Consent is a command attestation rather than a new database field. CancellationReason1000. Do not add InitialLines, order ReviewNotes, LocationReviewed, image Guid adapters or row-version parameters.

## Proposed services

| Service | Responsibilities |
| --- | --- |
| CatalogService | Bilingual search, multiple category and optional brand filtering, available/active products, nullable quantity cap, one optional image, Admin writes. |
| AddressService | Owned list/create/edit/delete, required pin and schema lengths, active zone and unique default address. |
| CartService/WishlistService | Authenticated Guid ownership, eligible catalog products, merged rows, quantity validation; no stock reservation. |
| CheckoutService | Normal/Prescription/Manual submission, Guid idempotency key, owned address snapshot, policy, optional coupon, private images and atomic Manual parent order/request. |
| OrderService | Staff quote/save/approve/reject for PendingReview, customer ownership queries, consent, current catalog prices, merged lines, policies, nonempty approval and price locking. |
| DeliveryService | Atomic Preparing driver assignment plus OutForDelivery; authorized confirmed Delivered/Returned; terminal guards. |
| CouponService | Optional order coupon, transactional usage limits, one usage/order, coupon ID agreement, reserve/use/release. |
| AccountService | Existing Identity managers, exactly one role, Customer-only public signup, Admin-only staff management, deactivate historical users. |

Return typed field/form validation errors. Avoid ownership leaks with NotFound. Enforce roles on the server, not menu visibility. Never trust posted prices, totals, availability, ownership or state. Quote and save use the same rules; mutation rechecks inside its transaction. Retain unique checkout/line constraints and atomic state predicates without a custom concurrency framework.

## Relationships and money

Order has optional Coupon and single optional CouponUsage; usage references Order and Coupon independently. User customer/driver/reviewer relationships are explicit. ProductRequest has nullable OrderId in DAL; new customer requests require a Manual parent. Reviewer/ReviewedBy maps to ReviewedRequests. Cart is one-to-one by CustomerId, addresses/wishlist reference the same Guid user. Restrictive deletion protects history.

Money uses decimal and server currency rounding. LineTotal is before coupons; coupon discount belongs only to Order. Pending prescription/manual totals are nullable. Finalized no-coupon discount is zero. Persist actual UTC timestamps only; no fake status history.
