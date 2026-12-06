# Ordering and delivery workflows

## Shared review

All order types enter PendingReview. Admin and Pharmacist share one editor and can add, change, remove and replace products before preparation. Additions/increased quantities require confirmation that customer consent was obtained, for example by phone; there is no extra customer electronic approval. Current order items are the source of truth, without duplicate original lines. Duplicate rows merge; nullable MaxOrderQuantity, availability and current catalog prices are checked.

Quote/calculation previews do not commit. Save retains current modifications across navigation in the shared mock store. Approve requires a nonempty valid order, records supported reviewer/time fields and ConfirmedAt, then starts Preparing and locks prices/items. Manual requests become Approved. Reject requires a reason, cancels the parent and rejects its request. ProductRequest.ReviewNotes remains; there are no order-level review notes.

## Customer workflows

- Normal: catalog -> cart -> checkout -> saved/new address, unavailable policy and optional coupon -> PendingReview.
- Prescription: dedicated page with one or more images, previews/removal and delivery selection; no cart required. Total is pending calculation. Staff view private images, select catalog lines and approve.
- Manual: dedicated request page accepts text, images or both. Create parent OrderType.Manual for ownership through Order.CustomerId. Keep ProductRequestImages separate. Image-only Description uses `Image-only product request / طلب منتج بالصور` because DAL Description is required. Legacy requests without OrderId need a backend ownership policy.

Address coordinates are mandatory hidden inputs populated by Leaflet click/drag/geolocation. Cairo only centers the map. District, landmark and details remain editable. Capture address and bilingual delivery-zone snapshots. Staff review location against zone and save corrected ZoneId/snapshots, without a duplicate location flag. Only driver pages show directions links; no map API/key is required.

## Pricing and policies

Line = unit price * quantity; subtotal = sum(lines); total = subtotal - order coupon discount + delivery fee. Revalidate coupon activity, dates, minimum subtotal, caps and global/per-customer limits. Invalid coupons require explicit removal. Unknown totals stay pending rather than zero. Cash on delivery only.

Replace selects an appropriate available alternative with a reason, or removes the line if none exists. Remove removes unavailable lines. Cancel cancels the entire order. Additions/replacements require consent attestation. Prescription order images remain required without inventing product prescription flags. Production clinical dispensing eligibility is future backend work.

## Delivery and cancellation

PendingReview -> Preparing -> OutForDelivery -> Delivered or Returned.

Admin/Pharmacist assign an active Driver while Preparing in one operation: DriverId and OutForDelivery. Assigned orders immediately appear in that driver's shared dashboard. Admin, Pharmacist or assigned Driver confirm Delivered/Returned only from OutForDelivery. Delivered, Returned and Cancelled are terminal. Only Delivered counts completed sales. Coupon usage becomes Used on delivery and Released on return/cancellation.

Customers cancel only PendingReview. Admin cancellation of nonterminal orders requires a reason. Pharmacist rejection applies only PendingReview. Drivers cannot access unassigned orders. The progress stepper uses current status; no historical timestamps are fabricated.

## Backend boundary

Development services are process-local; restart resets fixtures. Order mutations share per-order locks, not database/multi-instance guarantees. Future services must validate state and mutate atomically, enforce coupon limits and checkout uniqueness in transactions, and derive ownership from authenticated Guid claims. No inventory, online payment, product discounts, manufacturers, audit logs or status history. See BACKEND_INTEGRATION.md.
