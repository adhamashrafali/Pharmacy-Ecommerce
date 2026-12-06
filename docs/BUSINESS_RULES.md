# Business rules

WORKFLOWS.md defines the current behavior; DATABASE_COMPATIBILITY.md and SERVICE_CONTRACTS.md define the model/integration contract.

- Cash on delivery only; all orders require staff review.
- Many categories, optional brand, manually controlled availability, nullable product quantity cap.
- Admin/Pharmacist edit all PendingReview order types; additions/increased quantities require consent attestation without another customer electronic approval stage.
- Replace/Remove/Cancel policies, replacement reasons, nonempty approval and prescription images remain.
- Preparing locks prices/items. Active Driver assignment atomically enters OutForDelivery. Admin/Pharmacist/assigned Driver confirm Delivered/Returned. Delivered/Returned/Cancelled are terminal; only Delivered counts sales.
- Customer cancels PendingReview; Admin cancellation needs a reason. Drivers access assigned orders only.
- Optional order-level coupons revalidate activity, dates, caps and usage limits. Total = subtotal - coupon discount + fee. Uncalculated totals remain pending.
- Explicit valid map coordinates and owned address are mandatory. Shipping/zone snapshots persist; staff correct zone mismatch.
- One Identity role per user; public signup Customer-only. Deactivate historical users.
- No inventory, stock reservation, payment gateway, product discounts, manufacturers, audit logs or order history.

Mock behavior is process-local. Future BLL must revalidate authorization, money, ownership and state inside transactions. Production file validation/storage and clinical eligibility remain future work.
