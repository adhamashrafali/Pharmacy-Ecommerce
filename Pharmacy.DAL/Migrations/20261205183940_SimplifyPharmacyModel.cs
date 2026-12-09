using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pharmacy.DAL.Migrations
{
    /// <inheritdoc />
    public partial class SimplifyPharmacyModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Validate existing data and dependencies before any destructive DDL.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT ProductId FROM dbo.ProductImages GROUP BY ProductId HAVING COUNT(*) > 1)
                    THROW 51001, 'Multiple product images exist. Export and explicitly select one per product before migration; no images were deleted.', 1;
                IF EXISTS (SELECT 1 FROM dbo.Orders WHERE COALESCE(DirectDiscount,0) <> 0)
                   OR EXISTS (SELECT 1 FROM dbo.OrderItems WHERE COALESCE(DirectDiscount,0) <> 0 OR COALESCE(CouponDiscount,0) <> 0)
                    THROW 51002, 'Historical discounts need explicit reconciliation before changing computed totals.', 1;
                IF EXISTS (SELECT 1 FROM dbo.ProductRequests WHERE ReviewedBy IS NOT NULL AND ApplicationUserId IS NOT NULL AND ReviewedBy <> ApplicationUserId)
                    THROW 51003, 'Conflicting request reviewer IDs require manual reconciliation.', 1;
                IF EXISTS (SELECT 1 FROM dbo.ProductRequests r WHERE COALESCE(r.ReviewedBy,r.ApplicationUserId) IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUsers u WHERE u.Id=COALESCE(r.ReviewedBy,r.ApplicationUserId)))
                    THROW 51004, 'Orphaned request reviewers require reconciliation.', 1;
                IF EXISTS (SELECT 1 FROM sys.sql_expression_dependencies d
                    WHERE d.referenced_id IN (OBJECT_ID(N'dbo.CustomerOrderCounts'),OBJECT_ID(N'dbo.DriverOrders'))
                      AND d.referencing_id NOT IN (COALESCE(OBJECT_ID(N'dbo.CustomerOrderCounts'),0),COALESCE(OBJECT_ID(N'dbo.DriverOrders'),0),COALESCE(OBJECT_ID(N'dbo.TR_Orders_Locked'),0),COALESCE(OBJECT_ID(N'dbo.TR_OrderItems_Locked'),0)))
                    THROW 51005, 'Other SQL objects depend on the obsolete views. Review the preflight report first.', 1;
                IF EXISTS (SELECT 1 FROM sys.sql_expression_dependencies d
                    JOIN sys.columns c ON c.object_id=d.referenced_id AND c.column_id=d.referenced_minor_id
                    WHERE ((d.referenced_id=OBJECT_ID(N'dbo.Orders') AND c.name IN ('Version','DirectDiscount','Total'))
                        OR (d.referenced_id=OBJECT_ID(N'dbo.OrderItems') AND c.name IN ('DirectDiscount','CouponDiscount','LineTotal'))
                        OR (d.referenced_id=OBJECT_ID(N'dbo.Products') AND c.name='Version')
                        OR (d.referenced_id=OBJECT_ID(N'dbo.Carts') AND c.name='Version')
                        OR (d.referenced_id=OBJECT_ID(N'dbo.ProductImages') AND c.name IN ('IsPrimary','DisplayOrder'))
                        OR (d.referenced_id=OBJECT_ID(N'dbo.ProductRequests') AND c.name='ApplicationUserId'))
                      AND d.referencing_id NOT IN (OBJECT_ID(N'dbo.Orders'),OBJECT_ID(N'dbo.OrderItems'),OBJECT_ID(N'dbo.ProductImages'),COALESCE(OBJECT_ID(N'dbo.CustomerOrderCounts'),0),COALESCE(OBJECT_ID(N'dbo.DriverOrders'),0),COALESCE(OBJECT_ID(N'dbo.TR_Orders_Locked'),0),COALESCE(OBJECT_ID(N'dbo.TR_OrderItems_Locked'),0)))
                    THROW 51006, 'Other SQL objects depend on removed columns. Review the preflight report first.', 1;
                DROP TRIGGER IF EXISTS dbo.TR_Orders_Locked;
                DROP TRIGGER IF EXISTS dbo.TR_OrderItems_Locked;
                DROP VIEW IF EXISTS dbo.CustomerOrderCounts;
                DROP VIEW IF EXISTS dbo.DriverOrders;
                UPDATE dbo.ProductRequests SET ReviewedBy=ApplicationUserId WHERE ReviewedBy IS NULL AND ApplicationUserId IS NOT NULL;
                UPDATE dbo.Orders SET CouponDiscount=0 WHERE CouponId IS NULL AND Subtotal IS NOT NULL;
                """);
            migrationBuilder.DropColumn(name: "Total", table: "Orders");
            migrationBuilder.DropColumn(name: "LineTotal", table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK__Addresses__ZoneI__46E78A0C",
                table: "Addresses");

            migrationBuilder.DropForeignKey(
                name: "FK__CartItems__Custo__6EF57B66",
                table: "CartItems");

            migrationBuilder.DropForeignKey(
                name: "FK__CartItems__Produ__6FE99F9F",
                table: "CartItems");

            migrationBuilder.DropForeignKey(
                name: "FK__CouponUsages__3C34F16F",
                table: "CouponUsages");

            migrationBuilder.DropForeignKey(
                name: "FK__OrderItem__Order__2180FB33",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK__OrderItem__Produ__22751F6C",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK__Orders__CouponId__17036CC0",
                table: "Orders");

            migrationBuilder.DropForeignKey(
                name: "FK__Orders__ZoneId__123EB7A3",
                table: "Orders");

            migrationBuilder.DropForeignKey(
                name: "FK__Prescript__Order__2B0A656D",
                table: "PrescriptionImages");

            migrationBuilder.DropForeignKey(
                name: "FK__ProductCa__Categ__6477ECF3",
                table: "ProductCategories");

            migrationBuilder.DropForeignKey(
                name: "FK__ProductCa__Produ__6383C8BA",
                table: "ProductCategories");

            migrationBuilder.DropForeignKey(
                name: "FK__ProductIm__Produ__6754599E",
                table: "ProductImages");

            migrationBuilder.DropForeignKey(
                name: "FK__ProductRe__Reque__44CA3770",
                table: "ProductRequestImages");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductRequests_AspNetUsers_ApplicationUserId",
                table: "ProductRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductRequests_Orders",
                table: "ProductRequests");

            migrationBuilder.DropForeignKey(
                name: "FK__Products__BrandI__5AEE82B9",
                table: "Products");

            migrationBuilder.DropForeignKey(
                name: "FK_WishlistItems_AspNetUsers_CustomerId",
                table: "WishlistItems");

            migrationBuilder.DropForeignKey(
                name: "FK__WishlistI__Produ__73BA3083",
                table: "WishlistItems");

            migrationBuilder.DropIndex(
                name: "IX_ProductRequests_ApplicationUserId",
                table: "ProductRequests");

            migrationBuilder.DropIndex(
                name: "UX_ProductImages_Primary",
                table: "ProductImages");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Orders_Id_CouponId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "UQ__Orders__8190431D4DE975A4",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_CouponUsages_OrderId_CouponId",
                table: "CouponUsages");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ApplicationUserId",
                table: "ProductRequests");

            migrationBuilder.DropColumn(
                name: "DisplayOrder",
                table: "ProductImages");

            migrationBuilder.DropColumn(
                name: "IsPrimary",
                table: "ProductImages");

            migrationBuilder.DropColumn(
                name: "DirectDiscount",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CouponDiscount",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "DirectDiscount",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Carts");

            migrationBuilder.AlterColumn<long>(
                name: "CouponId",
                table: "Orders",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<decimal>(name: "Total", table: "Orders", type: "decimal(21,2)", nullable: true, computedColumnSql: "([Subtotal]-[CouponDiscount]+[DeliveryFee])", stored: true);

            migrationBuilder.AddColumn<decimal>(name: "LineTotal", table: "OrderItems", type: "decimal(31,2)", nullable: true, computedColumnSql: "([UnitPrice]*[Quantity])", stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductRequests_ReviewedBy",
                table: "ProductRequests",
                column: "ReviewedBy");

            migrationBuilder.CreateIndex(
                name: "UX_ProductImages_Product",
                table: "ProductImages",
                column: "ProductId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK__Addresses__ZoneI__46E78A0C",
                table: "Addresses",
                column: "ZoneId",
                principalTable: "DeliveryZones",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__CartItems__Custo__6EF57B66",
                table: "CartItems",
                column: "CustomerId",
                principalTable: "Carts",
                principalColumn: "CustomerId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__CartItems__Produ__6FE99F9F",
                table: "CartItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CouponUsages_Coupons_CouponId",
                table: "CouponUsages",
                column: "CouponId",
                principalTable: "Coupons",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CouponUsages_Orders_OrderId",
                table: "CouponUsages",
                column: "OrderId",
                principalTable: "Orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__OrderItem__Order__2180FB33",
                table: "OrderItems",
                column: "OrderId",
                principalTable: "Orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__OrderItem__Produ__22751F6C",
                table: "OrderItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__Orders__CouponId__17036CC0",
                table: "Orders",
                column: "CouponId",
                principalTable: "Coupons",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__Orders__ZoneId__123EB7A3",
                table: "Orders",
                column: "ZoneId",
                principalTable: "DeliveryZones",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__Prescript__Order__2B0A656D",
                table: "PrescriptionImages",
                column: "OrderId",
                principalTable: "Orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__ProductCa__Categ__6477ECF3",
                table: "ProductCategories",
                column: "CategoryId",
                principalTable: "Categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__ProductCa__Produ__6383C8BA",
                table: "ProductCategories",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__ProductIm__Produ__6754599E",
                table: "ProductImages",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__ProductRe__Reque__44CA3770",
                table: "ProductRequestImages",
                column: "RequestId",
                principalTable: "ProductRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductRequests_AspNetUsers_ReviewedBy",
                table: "ProductRequests",
                column: "ReviewedBy",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductRequests_Orders",
                table: "ProductRequests",
                column: "OrderId",
                principalTable: "Orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__Products__BrandI__5AEE82B9",
                table: "Products",
                column: "BrandId",
                principalTable: "Brands",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_WishlistItems_AspNetUsers_CustomerId",
                table: "WishlistItems",
                column: "CustomerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK__WishlistI__Produ__73BA3083",
                table: "WishlistItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("This migration removes data and externally defined SQL objects. Restore a verified backup instead of fabricating a lossy rollback.");
        }
    }
}
