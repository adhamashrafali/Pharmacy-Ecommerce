# Runtime mock removal

| Former component | Database-backed path |
| --- | --- |
| MockPharmacy and DevelopmentUiStore | Catalog, reference data, cart, wishlist, checkout, addresses and staff dashboards call the BLL. |
| DevelopmentOrderWorkflows | Order, review, coupon and delivery services persist and authorize workflow changes. |
| DevelopmentUiImages | Catalog and private image storage serve persisted image IDs through MVC endpoints. |
| DevelopmentAccounts | ASP.NET Core Identity authenticates database accounts and checks their active status and role on requests. |
| DevelopmentIdentityDelivery | ConfiguredIdentityDelivery uses the configured SMTP and HTTPS SMS providers. |

The optional Identity seeder creates actual database accounts when explicitly enabled in Development. It is disabled by default. Browser test fixtures and static visual assets remain. Legacy PowerShell smoke scripts that assume mock business records or a development message outbox require replacement fixtures before reuse.
