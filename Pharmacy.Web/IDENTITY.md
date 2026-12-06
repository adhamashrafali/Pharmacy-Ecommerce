# Identity UI and role integration

## Current implementation

The local solution has ApplicationUser : IdentityUser<Guid> and an IdentityDbContext. BLL has no implemented account services, and Program had no Identity/sign-in registration or existing authentication logic to integrate. The compatibility refactor explicitly configures the existing Guid user relationships without changing authentication or adding user tables.

The web project now has:

- Default MVC storefront and Customer-authorized Account/Checkout actions; public catalog access remains available.
- Areas/Admin with its own dashboard, catalog/reference management, user management, layout and navigation.
- Areas/Pharmacist with its own review queue, order details, layout and navigation.
- Areas/Driver with its own assigned deliveries, detail/map page, layout and navigation.
- Unified /Auth/Login, /Auth/Register, POST Logout, ForgotPassword, ResetPassword, ChangePassword and PhoneVerification.
- ViewModels project existing Identity properties; they are not new user tables. IDs stay Guid throughout account management, claims and ownership checks.

The old /Workspace endpoint and role-switching navigation have been removed. Area roles are fixed server-side. Posting a different role never grants access. Each development account stores exactly one role; registration ignores any posted role and always creates Customer. Only Admin can create Pharmacist/Driver accounts. There is no public Admin creation or role-changing endpoint.

## Development demonstration

DevelopmentAccounts and DevelopmentUiStore are registered only when ASPNETCORE_ENVIRONMENT=Development. The account adapter uses the existing ApplicationUser, Identity PasswordHasher, a single role per account, short-lived authentication cookies, antiforgery protection, a five-failure temporary login lockout, and security-stamp validation on every request. Deactivation, account edits and password changes revoke existing cookies. Logout is POST-only. Return URLs must be local. Reset/phone tokens expire in ten minutes and are single-use; password/account changes invalidate outstanding tokens.

Seeded development accounts (password for all: `Demo-Pharma!2026`):

| Email | Role |
| --- | --- |
| admin@demo.local | Admin |
| pharmacist@demo.local | Pharmacist |
| customer@demo.local | Customer |
| driver@demo.local | Driver |

Use the normal Login form; no role selector or impersonation endpoint exists. Seed accounts and any registered accounts are process-local and reset on restart. Development reset links and phone codes are explicitly displayed as a development outbox; no email or SMS is sent. Never use real credentials or personal data in these fixtures.

The development UI store shares catalog, order, request and address fixtures across roles so workflows can be demonstrated using separate browser sessions. Baskets and wishlists are keyed by the signed-in Guid. Staff see the shared queue; customer queries filter their order/address ownership. Logging out does not destroy another user's data. These fixtures are not a transactional or durable backend and must not be used for production concurrency or coupon enforcement.

Admin account screens provide customer list/details, pharmacist and driver management, staff creation, editable name/email/phone, and activate/deactivate operations. Roles are immutable in the demo. Accounts are never deleted. Related order/address information comes from current fixtures. Admin/Pharmacist reviews record the actual reviewer Guid and review time; Admin/Pharmacist assignment requires an active Driver account; drivers can only view and complete orders assigned to their Guid.

## Production behavior

No production authentication fallback is supplied. Development account/store services are absent outside Development. Login/register/password/phone actions return a 503 setup-unavailable page; development cookies are rejected. Protected Areas remain inaccessible. This intentionally prevents mock accounts, seeded passwords and development token displays from becoming production authentication.

Before release, replace this development boundary with UserManager<ApplicationUser>, SignInManager<ApplicationUser>, RoleManager<IdentityRole<Guid>>, the real EF stores and approved token/email/SMS services. Keep existing production authentication logic if subsequently implemented; do not register a competing authentication scheme. Replace the demo cookie validator with Identity security-stamp/account-active validation. Configure secure cookies, HTTPS, rate limiting, password/lockout policies and token providers. Do not expose reset tokens or verification codes in production pages or logs. Return generic password-recovery responses, verify phone ownership, and invalidate tokens after use or credential changes.

## Required backend authorization and invariants

1. Enforce exactly one allowed role (Admin, Pharmacist, Customer, Driver) for every user at creation and privileged update. Identity's user-role join permits multiple roles by default, so the schema alone does not enforce this. Use an atomic backend operation/transaction, reject zero/multiple roles, and issue only one role claim. Audit existing memberships before enabling sign-in. No schema workaround was made.
2. Public registration assigns Customer exclusively server-side. Staff creation requires Admin and accepts only Pharmacist or Driver. Privileged bootstrap/role changes require a separate controlled backend process. Never bind IsActive, role or permission fields from public registration.
3. Check IsActive at sign-in and on existing sessions; revoke sessions on deactivation or security-sensitive changes. Preserve identity and all historical foreign keys when disabling users. Never permanently delete accounts with order history.
4. Require Customer authorization and current-user ownership for every address, cart, wishlist, order, checkout and request operation. Derive the Guid from the authenticated principal, never posted CustomerId. Validate ownership again in the BLL/database query.
5. Require Admin for account/catalog/reference management; allow Admin or Pharmacist to assign an active Driver only while Preparing. Require Admin or Pharmacist for PendingReview quote/save/approve/reject; lock editing at Preparing. Allow Admin/Pharmacist to complete OutForDelivery orders; Driver completion and delivery details require Order.DriverId == current user. Never rely only on menu visibility.
6. Use concurrency/transaction checks for order transitions, assignment, price snapshots, checkout idempotency, coupon reservation and usage. The mock store does not replace these guarantees.

## Inspected user relationships and compatibility gaps

- Address.CustomerId is Guid and references ApplicationUser. Account address queries filter it; coordinate fields and Leaflet remain unchanged.
- Cart.CustomerId is Guid, with a one-to-one ApplicationUser.Cart relationship. CartItem belongs to Cart and Product. Mock cart storage is keyed by the authenticated Guid rather than introducing another customer table.
- WishlistItem uses CustomerId/ProductId as a composite key and has an ApplicationUser navigation; mock wishlist storage is owner-keyed.
- Order.CustomerId is Guid; optional DriverId and ReviewedBy reference users. ApplicationUser has CustomerOrders, DriverOrders and ReviewedOrders collections. Frontend order/review/assignment projections use these IDs.
- ProductRequest has optional OrderId and ReviewedBy, no CustomerId. Reviewer/ReviewedBy explicitly maps to ApplicationUser.ReviewedRequests with restrictive deletion. The migration reconciles and removes the accidental shadow FK.
- New product requests now create a parent Order with OrderType.Manual and use ProductRequest.OrderId → Order.CustomerId for ownership. The previous RequestOwners dictionary has been removed. Legacy standalone requests without OrderId still have no customer ownership path and require a backend retrieval policy; they are not shown to arbitrary customers. See ../docs/WORKFLOWS.md.
- Current migration safeguards are documented in ../docs/DATABASE_COMPATIBILITY.md.

## Verification

Stop previews before `dotnet build`. Run in Development with `dotnet run --project Pharmacy.Web --no-build --no-launch-profile --urls http://localhost:5088`. On restricted Windows hosts, set `Logging__EventLog__LogLevel__Default=None` for the preview to avoid EventLog permission failures.

On a fresh preview process run:

- `pwsh -File Pharmacy.Web/Tests/IdentitySmoke.ps1`
- `pwsh -File Pharmacy.Web/Tests/Smoke.ps1`
- `node --test --experimental-test-isolation=none Pharmacy.Web/Tests/DeliveryMap.test.cjs`

The role test advances seeded order 1001; restart the process before repeating it. The customer test creates a unique account, address and order. Production must reject seeded login, registration and development cookies; verify that gate when replacing the integration boundary.


