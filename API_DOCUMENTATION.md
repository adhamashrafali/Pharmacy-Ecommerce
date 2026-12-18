# API / HTTP Route Documentation

## Scope

This application is an ASP.NET Core MVC website with Razor views and cookie authentication. It does **not** currently publish a standalone REST API, API version prefix, Swagger UI, or OpenAPI document. Most routes return HTML pages or redirect after form submission. The `Review` quote command is the notable JSON response, documented below.

Routes use conventional MVC routing:

- Default area-free route: `/{controller}/{action}/{id?}`; `/` maps to `Home/Index`.
- Area route: `/{area}/{controller}/{action}/{id?}`; area dashboard defaults to `Dashboard/Index`.
- Unless stated otherwise, GET actions return an HTML page; POST actions process a form and return a page or redirect.
- Forms are protected by ASP.NET Core antiforgery validation. Include the generated antiforgery token for all POST requests.
- Authentication uses the application cookie. Role requirements are enforced on the server. Unauthorized users are redirected to `/Auth/Login`; authenticated users without permission receive `/Auth/AccessDenied` (403).

This is a route-level guide, not a machine-readable schema. MVC model validation and business rules may add field-specific errors to rendered pages. Numeric IDs are `long` unless noted; user/driver IDs are `Guid`.

## Roles

| Role | Access |
| --- | --- |
| Public | Home, catalog, product images, and authentication entry pages. |
| Customer | Account, addresses, orders, cart/wishlist mutations, checkout, product requests, and customer-owned private images. |
| Admin | Admin area, user/catalog/reference/coupon/report management, and order management. |
| Pharmacist | Pharmacist area, order review, and product request review. |
| Driver | Driver area, assigned order/delivery operations. |

## Public and storefront routes

| Method | Route | Access | Purpose / key inputs |
| --- | --- | --- | --- |
| GET | `/` or `/Home/Index` | Public | Home page with featured catalog content. |
| GET | `/Home/Privacy` | Public | Privacy page. |
| GET | `/Home/Error` | Public | Error page. |
| GET | `/Store` or `/Store/Index` | Public | Catalog listing. Query: `q`, `category`, `brandId`, `sort`, `available`, `page`. |
| GET | `/Store/Details/{id}` | Public | Product details for product `id`. |
| GET | `/Store/Cart` | Customer | View current cart. |
| GET | `/Store/Wishlist` | Customer | View current wishlist. |
| POST | `/Store/Add` | Customer | Add product. Form: `id`, optional `quantity` (default 1), optional local `returnUrl`. |
| POST | `/Store/Update` | Customer | Change cart quantity. Form: `id`, `quantity`. |
| POST | `/Store/Wish` | Customer | Toggle wishlist item. Form: `id`, optional local `returnUrl`. |
| GET | `/Store/Language` | Public | Select language. Query/form: `language`, optional local `returnUrl`. |
| GET | `/ProductImages/Image` | Public | Product image. Query: `productId`, `imageId`. |

## Authentication routes

| Method | Route | Access | Purpose / key inputs |
| --- | --- | --- | --- |
| GET, POST | `/Auth/Login` | Public | Sign in; POST fields include `Email`, `Password`, `RememberMe`, optional local `ReturnUrl`. |
| GET, POST | `/Auth/Register` | Public | Create a Customer account; role is assigned server-side. |
| POST | `/Auth/Logout` | Signed in | Sign out. POST only. |
| GET, POST | `/Auth/ForgotPassword` | Public | Request password recovery; response text does not disclose whether an account exists. |
| GET, POST | `/Auth/ResetPassword` | Public | Reset password. GET query: `userId` (`Guid`), `token`; POST includes those plus password fields. |
| GET, POST | `/Auth/ChangePassword` | Signed in | Change current password; POST includes current and new password. |
| GET | `/Auth/PhoneVerification` | Signed in | Show phone-verification state. Optional `returnUrl`. |
| POST | `/Auth/SendPhoneCode` | Signed in | Send a verification code. Optional `returnUrl`. |
| POST | `/Auth/PhoneVerification` | Signed in | Verify phone. Form includes `Code` and optional local `ReturnUrl`. |
| GET | `/Auth/AccessDenied` | Public | Access-denied page; responds with HTTP 403. |

## Customer account routes

All routes in this section require the Customer role unless the site redirects unauthenticated users to sign in.

| Method | Route | Purpose / key inputs |
| --- | --- | --- |
| GET | `/Account` or `/Account/Index` | Customer account dashboard. |
| GET | `/Account/Addresses` | List the current customer's addresses. |
| GET, POST | `/Account/Address/{id?}` | Show/create/edit an address. Optional `id` (`long`) and `returnUrl`; POST binds address fields. |
| POST | `/Account/DeleteAddress` | Delete an owned address. Form: `id` (`long`). |
| GET | `/Account/Orders` | List current customer's orders. Query: optional `status`, `page` (default 1). |
| GET | `/Account/Order/{id}` | View an owned order. `id` (`long`). |
| POST | `/Account/Cancel` | Cancel an eligible owned order. Form includes `id` and `reason`. |
| GET | `/Account/Requests` | List product requests for the customer. |
| GET | `/Account/Request` | Show manual product request form. |
| POST | `/Account/Request` | Submit a manual product request. Upload/form limit: 30,000,000 bytes. Requires verified phone when configured. |
| GET | `/Checkout` or `/Checkout/Index` | Start standard checkout. |
| POST | `/Checkout` or `/Checkout/Index` | Submit standard order. Upload/form limit: 30,000,000 bytes; verified phone required when configured. |
| GET | `/Checkout/Prescription` | Start prescription checkout. |
| POST | `/Checkout/Prescription` | Submit prescription order with its form data/uploads. Upload/form limit: 30,000,000 bytes; verified phone required when configured. |
| GET | `/Checkout/RequestProduct` | Redirect to `/Account/Request`. |
| POST | `/Checkout/RequestProduct` | Redirect to `/Account/Request`; manual product requests use `/Account/Request` for submission. |
| GET | `/OrderImages/Prescription` | Retrieve an authorized prescription image. Query: `orderId`, `imageId`. |
| GET | `/OrderImages/ProductRequestImage` | Retrieve an authorized product request image. Query: `requestId`, `imageId`. |

Customer resource ownership is checked server-side. A client must not provide or rely on a customer ID to access another user's resources.

## Shared staff delivery routes

| Method | Route | Access | Purpose / key inputs |
| --- | --- | --- | --- |
| POST | `/Delivery/Assign` | Admin or Pharmacist | Assign a driver. Form: `id` (order `long`), `driverId` (`Guid`). Business rules restrict assignment to eligible orders/active drivers. |
| POST | `/Delivery/Complete` | Admin, Pharmacist, or Driver | Submit a delivery outcome. Form: `id`, optional `confirmed` (default `false`), optional `outcome` (default `Delivered`; enum includes allowed business outcomes). Driver access is limited to assigned orders. |

Both routes require antiforgery tokens. Successful POSTs redirect to the relevant staff order page.

## Admin area

Base path: `/Admin`. Every route below requires Admin role.

| Method | Route | Purpose / key inputs |
| --- | --- | --- |
| GET | `/Admin` or `/Admin/Dashboard/Index` | Order dashboard. Query: `status`, `search`, `page`. |
| GET | `/Admin/Dashboard/Order/{id}` | Order details. |
| GET | `/Admin/Dashboard/Review/{id}` | Review/quote editor for a reviewable order. |
| POST | `/Admin/Dashboard/Review/{id}` | Order review command. Form includes order fields and `command`: `quote`, `calculate`, `save`, or `approve`. `quote` returns JSON (see below); `calculate` renders the page with calculation results; `save` and `approve` update the order. |
| POST | `/Admin/Dashboard/Reject` | Reject a reviewable order. Form: `id`, `reason`. |
| POST | `/Admin/Dashboard/Cancel` | Cancel an eligible order. Form: `id`, `reason`. |
| GET | `/Admin/Dashboard/Products` | Search/list products, including inactive entries. Query: `page`. |
| GET, POST | `/Admin/Dashboard/Product/{id?}` | Create or update a product. POST accepts product fields and optional image upload; request limit 6,000,000 bytes. |
| GET | `/Admin/Dashboard/Manage` | Reference-data or coupon management. Query `section`: `Categories`, `Brands`, `DeliveryZones`, or `Coupons` (default `Categories`). |
| POST | `/Admin/Dashboard/SaveBrand` | Create/update brand. Form: `BrandVm`. |
| POST | `/Admin/Dashboard/SaveCategory` | Create/update category. Form: `CategoryVm`. |
| POST | `/Admin/Dashboard/SaveZone` | Create/update delivery zone. Form: `ZoneVm`. |
| POST | `/Admin/Dashboard/SaveCoupon` | Create/update coupon. Form: `CouponVm`. |
| GET | `/Admin/Dashboard/Reports` | Sales/delivery report. Query: optional `from`, `to`, `type`, `driverId`. |
| GET | `/Admin/Users` or `/Admin/Users/Index` | List accounts. Query: `role`, `q`, `page`. |
| GET | `/Admin/Users/Details/{id}` | Account details. `id` is a `Guid`. |
| GET, POST | `/Admin/Users/Create` | Create staff account (Admin-managed). |
| GET, POST | `/Admin/Users/Edit/{id}` | Edit account fields. `id` is a `Guid`. |
| POST | `/Admin/Users/SetActive` | Activate/deactivate account. Form: `id` (`Guid`), `active` (`bool`). Accounts are not deleted by this action. |
| GET | `/Admin/ProductRequests` | List product requests. Query: optional `status`, `page`. |
| GET | `/Admin/ProductRequests/Details/{id}` | Product request details. |
| POST | `/Admin/ProductRequests/Review` | Review product request. Form: `requestId`, `decision`, optional `notes`, `returnTo`. |

## Pharmacist area

Base path: `/Pharmacist`. Every route below requires Pharmacist role.

| Method | Route | Purpose / key inputs |
| --- | --- | --- |
| GET | `/Pharmacist` or `/Pharmacist/Dashboard/Index` | Order dashboard. Query: `status`, `search`, `page`. |
| GET | `/Pharmacist/Dashboard/Order/{id}` | Order details. |
| GET | `/Pharmacist/Dashboard/Review/{id}` | Review/quote editor. |
| POST | `/Pharmacist/Dashboard/Review/{id}` | Same order review commands as the Admin area: `quote`, `calculate`, `save`, `approve`. |
| POST | `/Pharmacist/Dashboard/Reject` | Reject a reviewable order. Form: `id`, `reason`. |
| GET | `/Pharmacist/ProductRequests` | List product requests. Query: optional `status`, `page`. |
| GET | `/Pharmacist/ProductRequests/Details/{id}` | Product request details. |
| POST | `/Pharmacist/ProductRequests/Review` | Review product request. Form: `requestId`, `decision`, optional `notes`, `returnTo`. |
| POST | `/Delivery/Assign` | Shared assignment route; Admin/Pharmacist only. |
| POST | `/Delivery/Complete` | Shared completion route. |

## Driver area

Base path: `/Driver`. Every route below requires Driver role.

| Method | Route | Purpose / key inputs |
| --- | --- | --- |
| GET | `/Driver` or `/Driver/Dashboard/Index` | Assigned delivery dashboard. Query: optional `status`, `page`. |
| GET | `/Driver/Dashboard/Order/{id}` | View an order assigned to the current driver. |
| POST | `/Delivery/Complete` | Complete/record outcome for an assigned delivery. Form: `id`, optional `confirmed`, optional `outcome`. |

## JSON order quote response

The POST action `/Admin/Dashboard/Review/{id}` or `/Pharmacist/Dashboard/Review/{id}` returns JSON when form field `command=quote` is supplied. The request is still an antiforgery-protected MVC form post, not an unauthenticated JSON API.

Example response shape:

```json
{
  "errors": [],
  "subtotal": 120.00,
  "discount": 0.00,
  "delivery": 15.00,
  "total": 135.00,
  "cancelRequired": false,
  "lines": [
    { "productId": 42, "quantity": 2, "total": 120.00 }
  ]
}
```

Values depend on the current order, catalog, delivery zone, coupon, and business rules. On invalid input the `errors` array contains validation messages; calculation fields can be null. The response contract is defined in `OrderEditorControllerBase.Review` and may change with that code.

## Common response behavior

- HTML GET pages return MVC views; successful form submissions commonly redirect.
- Invalid form data usually re-renders the page with field errors; some invalid requests return `400 Bad Request`.
- Missing resources can return `404 Not Found`.
- Authentication/authorization failures redirect or return `403` through the access-denied page.
- Business rule and state failures are mapped by the web layer to user-facing error responses/pages.
- State-changing POST actions require a valid antiforgery token. Use the website's forms or send the corresponding token cookie and form field.
- Do not treat the development/mock integration adapters as guarantees of production-grade persistence or concurrency. See `docs/SERVICE_CONTRACTS.md` and `Pharmacy.Web/IDENTITY.md`.
