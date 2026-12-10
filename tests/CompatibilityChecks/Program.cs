using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;

if (args.Contains("--orders"))
{
    await OrderChecks.RunAsync();
    return;
}

// Model-only checks. No SQL connection is opened.
using var db = new PharmacyDbContext(new DbContextOptionsBuilder<PharmacyDbContext>()
    .UseSqlServer("Server=unused;Database=ModelChecks;Integrated Security=true;TrustServerCertificate=true").Options);
var model = db.GetService<IDesignTimeModel>().Model;
var checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
IEntityType Entity<T>() => model.FindEntityType(typeof(T))!;
foreach (var entity in model.GetEntityTypes())
{
    // Shared join entities legitimately have indexer properties, not accidental user FKs.
    Check(!entity.GetForeignKeys().SelectMany(f => f.Properties).Any(p => p.IsShadowProperty()), $"Shadow FK: {entity.Name}");
    Check(entity.GetViewName() == null, $"Obsolete view: {entity.Name}");
    Check(!entity.GetDeclaredTriggers().Any(), $"Obsolete trigger: {entity.Name}");
}
var order = Entity<Order>();
Check(order.FindProperty(nameof(Order.CouponId))!.IsNullable, "Coupon must be optional");
Check(order.GetKeys().Count() == 1, "No composite coupon alternate key");
var usage = Entity<CouponUsage>();
Check(usage.FindPrimaryKey()!.Properties.Single().Name == nameof(CouponUsage.OrderId), "Usage PK");
Check(usage.GetForeignKeys().Single(f => f.PrincipalEntityType == order).IsUnique, "Usage/order one-to-one");
Check(usage.GetForeignKeys().Single(f => f.PrincipalEntityType == Entity<Coupon>()).Properties.Single().Name == nameof(CouponUsage.CouponId), "Independent coupon FK");
foreach (var type in new[] { typeof(Order), typeof(Cart), typeof(Product) })
    Check(model.FindEntityType(type)!.FindProperty("Version") == null, "Application Version removed");
Check(Entity<ApplicationUser>().FindProperty("ConcurrencyStamp")!.IsConcurrencyToken, "Identity concurrency preserved");
Check(Entity<ApplicationUser>().FindProperty("SecurityStamp") != null, "Identity security preserved");
var request = Entity<ProductRequest>();
Check(request.FindProperty("ApplicationUserId") == null, "No shadow request reviewer");
Check(request.GetForeignKeys().Any(f => f.PrincipalEntityType == Entity<ApplicationUser>() && f.Properties.Single().Name == "ReviewedBy"), "Explicit request reviewer");
Check(Entity<Product>().FindProperty("MaxOrderQuantity")!.IsNullable, "Nullable maximum");
Check(Entity<Product>().FindProperty("BrandId")!.IsNullable, "Nullable brand");
Check(Entity<Product>().GetSkipNavigations().Any(n => n.Name == "Categories"), "Many categories");
var image = Entity<ProductImage>();
Check(image.GetIndexes().Any(i => i.IsUnique && i.Properties.Single().Name == "ProductId" && i.GetFilter() == null), "Unfiltered single-image index");
Check(image.GetProperties().Select(p => p.Name).Order().SequenceEqual(new[] { "Id", "ObjectKey", "ProductId" }), "Simple image columns");
foreach (var type in new[] { typeof(ProductImage), typeof(PrescriptionImage), typeof(ProductRequestImage) })
    Check(model.FindEntityType(type)!.FindProperty("Id")!.ClrType == typeof(long), "Long image IDs");
Check(order.FindProperty("DirectDiscount") == null && Entity<OrderItem>().FindProperty("DirectDiscount") == null && Entity<OrderItem>().FindProperty("CouponDiscount") == null, "Removed discount columns");
Check(order.FindProperty("Total")!.GetComputedColumnSql() == "([Subtotal]-[CouponDiscount]+[DeliveryFee])", "Order formula");
Check(Entity<OrderItem>().FindProperty("LineTotal")!.GetComputedColumnSql() == "([UnitPrice]*[Quantity])", "Line formula");
Check((int)OrderStatus.Cancelled == 4 && (int)OrderStatus.Returned == 5 && Enum.GetValues<OrderStatus>().Length == 6, "Explicit statuses");
Check(order.FindProperty("Status")!.GetTypeMapping().Converter!.ProviderClrType == typeof(string), "Status string storage");
var assembly = db.GetService<IMigrationsAssembly>();
var migration = assembly.CreateMigration(assembly.Migrations.Single(x => x.Key.EndsWith("_SimplifyPharmacyModel")).Value, db.Database.ProviderName!);
var operations = migration.UpOperations.ToList();
int Drop(string table, string column) => operations.FindIndex(o => o is DropColumnOperation d && d.Table == table && d.Name == column);
Check(Drop("Orders", "Total") < Drop("Orders", "DirectDiscount"), "Drop dependent computed total first");
Check(Drop("OrderItems", "LineTotal") < Drop("OrderItems", "CouponDiscount"), "Drop dependent line total first");
Check(operations[0] is SqlOperation sql && sql.Sql.Contains("THROW 51001") && sql.Sql.Contains("DROP TRIGGER IF EXISTS") && sql.Sql.Contains("DROP VIEW IF EXISTS"), "Preflight guards and explicit object drops");
Check(!db.Database.HasPendingModelChanges(), "Migration snapshot matches model");
Console.WriteLine($"PASS: {checks} model and migration compatibility checks; no database connection.");
