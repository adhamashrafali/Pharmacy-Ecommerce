# Pharmacy MVC frontend

Run in Development: `dotnet run --project Pharmacy.Web --no-launch-profile --urls http://localhost:5088`. Stop previews before `dotnet build`. On restricted Windows hosts set Logging__EventLog__LogLevel__Default=None. See IDENTITY.md for accounts and production integration.

Default MVC storefront and Admin/Pharmacist/Driver Areas retain branding, responsive cards, Arabic RTL/English LTR, shared editor and Leaflet/OSM maps. Hidden coordinates require a visual selection or geolocation. Customers see no raw GPS or directions controls; drivers retain an external directions link without API keys.

Products use multiple int CategoryIds, nullable int BrandId/MaxOrderQuantity and one optional long-ID image. Brands have one Name. Orders use actual six DAL statuses, including Returned; the stepper uses current state only. Prescription/request images remain multiple/private. Pricing uses only order coupon discount; uncalculated totals remain pending. No unsupported product flags, duplicate originals, order review notes, location flags or application versions.

IPharmacyUiService/MockPharmacy and Development services isolate fixtures. All roles share orders; customer data is filtered by Guid. No UI operation writes SQL. See ../docs/WORKFLOWS.md, ../docs/BACKEND_INTEGRATION.md and ../docs/DATABASE_COMPATIBILITY.md for contracts and migration safeguards.

Tests contains Node map/upload/delivery tests and PowerShell storefront/Identity/workflow/editor/delivery smoke suites. Restart the Development process before repeating seeded Identity tests. Mock tests do not establish SQL or production readiness.
