# Backend integration

## Orders, OrderItems and PrescriptionImages

- Checkout uses the customer's database cart and saved delivery address. It snapshots shipping and product details, reserves an optional coupon, inserts the order and clears the cart in one transaction. The unique customer and checkout key pair makes a completed submission safe to retry.
- Prescription checkout accepts one to five PNG or JPEG files up to 5 MB each. It checks the reported format against the decoded file and writes through private storage. SQL records and object keys are tied to the same order. A known pre-commit failure cleans up staged objects. If commit acknowledgement is lost, files are retained because the commit outcome may be unknown. A response-loading failure after commit leaves the order and images intact.
- Customers can only query their own orders. Staff can search and filter paginated queues by status, order ID, shipping name or phone. Drivers only see assigned orders, with private attachments excluded. The image service checks active Identity membership, role and ownership before returning content.
- Admin and Pharmacist share the editor for quoting, saving, approving and rejecting orders. Changes validate availability, quantity limits, customer consent and coupon eligibility. The database status guard serializes changes with cancellation and dispatch. Approval transitions a nonempty order to Preparing and locks the item and price snapshots.
- Pricing uses current catalog prices during review, an order-level coupon and the active zone's fee. SQL computes line totals and the order total. For prescriptions and linked manual orders, amounts are unknown until staff review. The delivery-zone model has a flat fee and has no free-delivery threshold.
- The checkout address forms now use the existing address contract. Order workflows also reuse the existing cart, reference data, Identity, coupon, dashboard, private image storage and delivery services. The standalone product-request workflow and the existing delivery-service implementation stay in place. All runtime order flows now use the same database-backed services.

## Migration and deployment

Read DATABASE_COMPATIBILITY.md and sql/SimplificationPreflight.sql. The migration guards multiple images, historical nonzero removed discounts, conflicting/orphaned reviewers and dependent SQL objects; computed-column changes are ordered safely. No live database has been changed. Rehearse against a restored SQL Server copy and reconcile differences from the init baseline before deployment.

## Verification

Stop previews before building. Node tests cover maps, uploads and delivery confirmation. HTTP smoke suites cover storefront, Identity, all ordering paths, both staff editors and delivery roles. Use a fresh Development process for repeated seeded Identity tests. Legacy database-free PowerShell smoke scripts describe retired fixture behavior. Use the SQL checks and real-account HTTP verification for the current integration. To exercise persistence, set PHARMACY_TEST_SQL to a test SQL Server connection with create-database permission and run `dotnet run --project tests/CompatibilityChecks -- --orders`. The suite creates and drops a uniquely named test database. Run the same project without arguments for the model and migration checks.


## Documentation precedence

The November planning Word documents (Project Planning & Management.docx and Requirements Gathering.docx) are historical planning inputs. Their two-attempt delivery, notification/COD-ledger and older status descriptions are superseded by WORKFLOWS.md and the current DAL; they do not authorize new features. Current implementation contracts are the Markdown documents in this directory. See VERIFICATION.md for this revision's test results and limitations.
