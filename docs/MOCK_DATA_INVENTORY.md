# Mock data inventory

| Component | Boundary |
| --- | --- |
| DevelopmentUiStore | Shared process-local products, categories, brands, zones, coupons, orders, requests, addresses and coupon usages; replace with BLL queries/transactions. |
| MockPharmacy/IPharmacyUiService | View-facing adapter; customer carts/wishlists keyed by Guid. Public production catalog fixtures are not persistence. |
| DevelopmentOrderWorkflows | Submission/review/pricing/coupon demonstration; current price/address snapshots, no duplicate originals. |
| DevelopmentUiImages | Interlocked long IDs and bounded in-memory bytes. One optional product image and separate multiple prescription/request images. |
| DevelopmentAccounts | Existing ApplicationUser with development password hashing/cookies/tokens; replace with real Identity services and delivery. |
| UiText | Central Arabic/English labels, not storage or authorization. |

Restart resets fixtures; Save survives navigation only within the process. All roles reference shared orders. Per-order locks do not make this a transactional database; checkout/coupon race guarantees remain future work. Requests derive ownership from Manual parent orders, with no separate owner table. Lookup keys are int, coupon/image keys long. No image Guid mapping or application version cache exists.

Development accounts: admin/pharmacist/customer/driver@demo.local, password Demo-Pharma!2026. Do not use real personal data. IDs and image bytes reset on restart.
