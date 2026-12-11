# PharmaCare Pharmacy System

PharmaCare is a bilingual (Arabic/English) pharmacy storefront and operations system built with ASP.NET Core MVC. Customers can browse the catalog, manage a cart and wishlist, submit standard, prescription, or manual product requests, and track orders. Admin, pharmacist, and driver areas support catalog/reference management, order review, account administration, reporting, and delivery workflows.

> **Application type:** This repository implements a server-rendered MVC web application. It does not expose a separate, general-purpose REST/JSON API or an OpenAPI/Swagger specification. The route reference in [API_DOCUMENTATION.md](API_DOCUMENTATION.md) describes the implemented HTTP page/form endpoints and the one JSON order-quote response.

## Features

- Arabic and English storefront interface.
- Product catalog search, filters, product images, cart, wishlist, and checkout.
- Standard, prescription, and manual product request workflows.
- Customer account, address, order, and phone verification pages.
- Role-protected Admin, Pharmacist, and Driver work areas.
- Catalog, categories, brands, delivery zones, coupons, and user management.
- Order review/quoting, assignment, delivery completion, and sales/delivery reports.

## Technologies

- C# and .NET 10 / ASP.NET Core MVC with Razor views.
- Entity Framework Core 10 with SQL Server provider and code-first migrations.
- ASP.NET Core Identity for users, roles, cookies, and password/token workflows.
- Bootstrap, jQuery, and Leaflet for the web interface and delivery maps.
- SkiaSharp for image handling.
- PowerShell and Node-based workflow/smoke checks under `Pharmacy.Web/Tests`.

The solution is divided into three projects:

| Project | Responsibility |
| --- | --- |
| `Pharmacy.Web` | MVC website, controllers, views, authentication, and browser-facing routes. |
| `Pharmacy.BLL` | Business services, validation, DTOs, and workflow rules. |
| `Pharmacy.DAL` | EF Core context, entities, SQL Server configuration, and migrations. |

## Requirements

- Windows is the most straightforward environment because the supplied launch profile and native image assets target Windows.
- .NET 10 SDK (the projects target `net10.0`).
- SQL Server or SQL Server LocalDB, with a database instance available to the app.
- Visual Studio 2022 with the .NET 10 workload, or the .NET CLI.
- Internet access for initial NuGet package restore.

## Setup and run

1. Extract the project archive and open a terminal in the folder containing `PharmacySystem.slnx`.
2. Install/verify the .NET 10 SDK with `dotnet --list-sdks`.
3. Configure the database connection before running the application. Edit `Pharmacy.Web/appsettings.Development.json` or set the `ConnectionStrings__Pharmacy` environment variable. Example for SQL Server LocalDB:

   ```text
   Server=(localdb)\MSSQLLocalDB;Database=PharmaCare;Trusted_Connection=True;TrustServerCertificate=True
   ```

   The supplied development settings contain a machine-specific SQL Server Express instance; replace it with an instance available on your computer.
4. From the solution directory, restore packages and apply the EF Core migrations:

   ```powershell
   dotnet restore .\PharmacySystem.slnx
   dotnet tool install --global dotnet-ef --version 10.0.16
   dotnet ef database update --project .\Pharmacy.DAL\Pharmacy.DAL.csproj --startup-project .\Pharmacy.Web\Pharmacy.Web.csproj
   ```

   If `dotnet-ef` is already installed, update it to a compatible 10.0.x version instead of installing it again. Database migrations are not applied automatically during startup.
5. Start the website:

   ```powershell
   dotnet run --project .\Pharmacy.Web\Pharmacy.Web.csproj
   ```

   The launch profile uses `https://localhost:52777` and `http://localhost:52778`. Alternatively:

   ```powershell
   dotnet run --project .\Pharmacy.Web\Pharmacy.Web.csproj --urls http://localhost:5088
   ```
6. Browse to the URL printed by `dotnet run`. The root path opens the storefront.

## Identity and environment configuration

The project uses ASP.NET Core Identity backed by SQL Server. Public registration creates Customer accounts only; staff accounts are created through the Admin area. Password rules require at least 12 characters, uppercase and lowercase letters, a digit, and a non-alphanumeric character. Phone verification is required for order submission by default (`Identity:RequireVerifiedPhoneForOrders`).

Configure identity delivery before using password recovery or phone verification:

- Email: `Identity:PublicBaseUrl` (HTTPS URL) and `Identity:Smtp:Host`, `Port`, `From`, `UseSsl`, `Username`, and `Password`.
- SMS: `Identity:Sms:Endpoint` (HTTPS URL) and optional `Identity:Sms:ApiKey`. The app sends JSON `{ "to": "...", "message": "..." }` to the configured endpoint.
- Keep credentials in user secrets or environment variables; do not commit production secrets.

Development demo-account seeding is disabled in the supplied configuration. To enable it intentionally for a local development database, set `Seed:DemoAccounts=true`, `Seed:DemoPassword` to a password meeting the Identity policy, and configure `Seed:AdminEmail` / `Seed:AdminPassword` as needed. Review `Pharmacy.BLL/Services/IdentitySeeder.cs` for the exact seeded accounts and guardrails. Do not use demo credentials or demo data in production.

The project contains development-only/demo workflow components and project documentation that describe a production integration boundary. Review `Pharmacy.Web/IDENTITY.md`, `docs/BACKEND_INTEGRATION.md`, and `docs/SERVICE_CONTRACTS.md` before deploying. Configure HTTPS, database backup, identity delivery, image storage, and production secrets for any real deployment.

## Typical user workflows

### Customer

1. Open **Register** and create a customer account, or sign in at **Login**.
2. Browse or search the catalog and open a product to see details.
3. Add products to the cart or save them to the wishlist.
4. Add a delivery address, including a map location when requested.
5. Verify the registered phone number if prompted.
6. Submit a standard checkout, prescription order (with prescription image), or product request.
7. Use **Account → Orders** to review status and details. Use the account request pages to track manual product requests.

### Staff

1. Sign in using a role account provisioned by the administrator.
2. Admins manage catalog/reference data and staff/customer accounts, review orders, assign drivers, and view reports.
3. Pharmacists review orders and product requests, prepare quotes, and approve/reject reviewable requests.
4. Drivers open assigned deliveries and record an allowed delivery outcome.

The exact pages and request methods are listed in [API_DOCUMENTATION.md](API_DOCUMENTATION.md). All browser form POSTs require the ASP.NET Core antiforgery token.

## Configuration reference

| Setting | Purpose |
| --- | --- |
| `ConnectionStrings:Pharmacy` | SQL Server connection used by EF Core. |
| `Identity:PublicBaseUrl` | Public HTTPS origin used to build password reset links. |
| `Identity:Smtp:*` | SMTP delivery settings for password recovery. |
| `Identity:Sms:Endpoint`, `Identity:Sms:ApiKey` | Phone verification SMS provider settings. |
| `Identity:RequireVerifiedPhoneForOrders` | Requires a verified phone before checkout/request submission. |
| `PrivateImageStorage:Root` | Root path for private prescription/request images. |
| `Seed:*` | Optional development/demo identity seeding controls. |

## Repository documentation

- [API_DOCUMENTATION.md](API_DOCUMENTATION.md) — browser-facing routes, roles, request behavior, and JSON quote response.
- `Pharmacy.Web/IDENTITY.md` — identity behavior and production boundary.
- `docs/BACKEND_INTEGRATION.md` and `docs/SERVICE_CONTRACTS.md` — backend integration notes and service contracts.
- `docs/WORKFLOWS.md` and `docs/BUSINESS_RULES.md` — workflow and domain rules.
- `docs/DATABASE_COMPATIBILITY.md` — schema/migration compatibility notes.

## License

No license file was identified in the supplied project archive. Contact the project owner for reuse and distribution terms.
