# Compatibility refactor verification — 2026-12-05

Branch: codex/pharmacare-frontend. Tests use development fixtures; no database update was executed.

## Results

- `dotnet build --no-restore`: passed, 0 errors and 0 warnings on the final incremental build. A clean DAL build can still report the existing CS8981 warning for the historical lowercase init migration class.
- `dotnet run --project tests/CompatibilityChecks`: 101 model/migration assertions passed without opening a database connection. Covers optional coupon keys, explicit user FKs/no shadows, image cardinality/types, removed versions/discounts/views/triggers, computed formulas/order and snapshot parity.
- Node DeliveryMap/DeliveryActions/OrderUploads suites: 18 passed, including mandatory selected location, geolocation behavior, draggable pin, hidden coordinates, upload removal and confirmation.
- HTTP suites on one fresh Development process, in order: Smoke 52, IdentitySmoke 88, OrderEditorSmoke 149, DeliveryWorkflowSmoke 381, WorkflowSmoke 95, CompatibilitySmoke 37; total 802 assertions.
- Delivery covers both assignment roles and each completion role with Delivered and Returned, final-state rejection, inactive/wrong-role drivers, ownership, confirmation and shared status. Final orders expose no cancellation form.
- Compatibility covers missing/invalid location, schema length, consent, unlimited nullable maximum, multi-category filtering, nullable brand, long image IDs, image replacement/removal, and typed/invalid reference forms.

## Browser checks

Ran the actual application in the in-app browser. Inspected desktop Admin editor/product form and rendered Leaflet map. Added a catalog product through search and saved it with consent. Customer address save was blocked without a pin, then succeeded after a map click; District/Landmark remained available and no visible GPS fields appeared.

Homepage was measured at 1920, 1440, 1280, 1024, 768 and 390px in English LTR and Arabic RTL. All cases had no document horizontal overflow and vertically independent category/product/request sections. Product columns were 4/4/4/3/2/2 respectively. Inspected desktop and mobile screenshots, including the RTL product grid and request banner. No browser errors were reported during editor verification. Preview processes were stopped after testing.

## Limits

Migration SQL was generated and reviewed, not executed against SQL Server. The generated review script requires SQLCMD error-stop mode. Live data/dependency validation, a restored-backup migration rehearsal, production image decoding/storage, real Identity delivery and BLL transactional/concurrency tests remain backend/deployment work. EF tooling locally reports 10.0.12 versus runtime 10.0.15; model generation and snapshot checks succeeded. EF also reports the existing ProductRequestStatus default/sentinel warning: CLR zero inserts use the Pending database default; callers should explicitly assign valid enum values.
