-- Review on a restored backup. SQLCMD mode is REQUIRED to stop on any error.
:ON ERROR EXIT
SET XACT_ABORT ON;
GO
BEGIN TRANSACTION;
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
      AND d.referencing_id NOT IN (OBJECT_ID(N'dbo.Orders'),OBJECT_ID(N'dbo.OrderItems'),COALESCE(OBJECT_ID(N'dbo.CustomerOrderCounts'),0),COALESCE(OBJECT_ID(N'dbo.DriverOrders'),0),COALESCE(OBJECT_ID(N'dbo.TR_Orders_Locked'),0),COALESCE(OBJECT_ID(N'dbo.TR_OrderItems_Locked'),0)))
    THROW 51006, 'Other SQL objects depend on removed columns. Review the preflight report first.', 1;
DROP TRIGGER IF EXISTS dbo.TR_Orders_Locked;
DROP TRIGGER IF EXISTS dbo.TR_OrderItems_Locked;
DROP VIEW IF EXISTS dbo.CustomerOrderCounts;
DROP VIEW IF EXISTS dbo.DriverOrders;
UPDATE dbo.ProductRequests SET ReviewedBy=ApplicationUserId WHERE ReviewedBy IS NULL AND ApplicationUserId IS NOT NULL;
UPDATE dbo.Orders SET CouponDiscount=0 WHERE CouponId IS NULL AND Subtotal IS NOT NULL;

DECLARE @var nvarchar(max);
SELECT @var = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Orders]') AND [c].[name] = N'Total');
IF @var IS NOT NULL EXEC(N'ALTER TABLE [Orders] DROP CONSTRAINT ' + @var + ';');
ALTER TABLE [Orders] DROP COLUMN [Total];

DECLARE @var1 nvarchar(max);
SELECT @var1 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[OrderItems]') AND [c].[name] = N'LineTotal');
IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [OrderItems] DROP CONSTRAINT ' + @var1 + ';');
ALTER TABLE [OrderItems] DROP COLUMN [LineTotal];

ALTER TABLE [Addresses] DROP CONSTRAINT [FK__Addresses__ZoneI__46E78A0C];

ALTER TABLE [CartItems] DROP CONSTRAINT [FK__CartItems__Custo__6EF57B66];

ALTER TABLE [CartItems] DROP CONSTRAINT [FK__CartItems__Produ__6FE99F9F];

ALTER TABLE [CouponUsages] DROP CONSTRAINT [FK__CouponUsages__3C34F16F];

ALTER TABLE [OrderItems] DROP CONSTRAINT [FK__OrderItem__Order__2180FB33];

ALTER TABLE [OrderItems] DROP CONSTRAINT [FK__OrderItem__Produ__22751F6C];

ALTER TABLE [Orders] DROP CONSTRAINT [FK__Orders__CouponId__17036CC0];

ALTER TABLE [Orders] DROP CONSTRAINT [FK__Orders__ZoneId__123EB7A3];

ALTER TABLE [PrescriptionImages] DROP CONSTRAINT [FK__Prescript__Order__2B0A656D];

ALTER TABLE [ProductCategories] DROP CONSTRAINT [FK__ProductCa__Categ__6477ECF3];

ALTER TABLE [ProductCategories] DROP CONSTRAINT [FK__ProductCa__Produ__6383C8BA];

ALTER TABLE [ProductImages] DROP CONSTRAINT [FK__ProductIm__Produ__6754599E];

ALTER TABLE [ProductRequestImages] DROP CONSTRAINT [FK__ProductRe__Reque__44CA3770];

ALTER TABLE [ProductRequests] DROP CONSTRAINT [FK_ProductRequests_AspNetUsers_ApplicationUserId];

ALTER TABLE [ProductRequests] DROP CONSTRAINT [FK_ProductRequests_Orders];

ALTER TABLE [Products] DROP CONSTRAINT [FK__Products__BrandI__5AEE82B9];

ALTER TABLE [WishlistItems] DROP CONSTRAINT [FK_WishlistItems_AspNetUsers_CustomerId];

ALTER TABLE [WishlistItems] DROP CONSTRAINT [FK__WishlistI__Produ__73BA3083];

DROP INDEX [IX_ProductRequests_ApplicationUserId] ON [ProductRequests];

DROP INDEX [UX_ProductImages_Primary] ON [ProductImages];

ALTER TABLE [Orders] DROP CONSTRAINT [AK_Orders_Id_CouponId];

DROP INDEX [UQ__Orders__8190431D4DE975A4] ON [Orders];

DROP INDEX [IX_CouponUsages_OrderId_CouponId] ON [CouponUsages];

DECLARE @var2 nvarchar(max);
SELECT @var2 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Products]') AND [c].[name] = N'Version');
IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Products] DROP CONSTRAINT ' + @var2 + ';');
ALTER TABLE [Products] DROP COLUMN [Version];

DECLARE @var3 nvarchar(max);
SELECT @var3 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[ProductRequests]') AND [c].[name] = N'ApplicationUserId');
IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [ProductRequests] DROP CONSTRAINT ' + @var3 + ';');
ALTER TABLE [ProductRequests] DROP COLUMN [ApplicationUserId];

DECLARE @var4 nvarchar(max);
SELECT @var4 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[ProductImages]') AND [c].[name] = N'DisplayOrder');
IF @var4 IS NOT NULL EXEC(N'ALTER TABLE [ProductImages] DROP CONSTRAINT ' + @var4 + ';');
ALTER TABLE [ProductImages] DROP COLUMN [DisplayOrder];

DECLARE @var5 nvarchar(max);
SELECT @var5 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[ProductImages]') AND [c].[name] = N'IsPrimary');
IF @var5 IS NOT NULL EXEC(N'ALTER TABLE [ProductImages] DROP CONSTRAINT ' + @var5 + ';');
ALTER TABLE [ProductImages] DROP COLUMN [IsPrimary];

DECLARE @var6 nvarchar(max);
SELECT @var6 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Orders]') AND [c].[name] = N'DirectDiscount');
IF @var6 IS NOT NULL EXEC(N'ALTER TABLE [Orders] DROP CONSTRAINT ' + @var6 + ';');
ALTER TABLE [Orders] DROP COLUMN [DirectDiscount];

DECLARE @var7 nvarchar(max);
SELECT @var7 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Orders]') AND [c].[name] = N'Version');
IF @var7 IS NOT NULL EXEC(N'ALTER TABLE [Orders] DROP CONSTRAINT ' + @var7 + ';');
ALTER TABLE [Orders] DROP COLUMN [Version];

DECLARE @var8 nvarchar(max);
SELECT @var8 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[OrderItems]') AND [c].[name] = N'CouponDiscount');
IF @var8 IS NOT NULL EXEC(N'ALTER TABLE [OrderItems] DROP CONSTRAINT ' + @var8 + ';');
ALTER TABLE [OrderItems] DROP COLUMN [CouponDiscount];

DECLARE @var9 nvarchar(max);
SELECT @var9 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[OrderItems]') AND [c].[name] = N'DirectDiscount');
IF @var9 IS NOT NULL EXEC(N'ALTER TABLE [OrderItems] DROP CONSTRAINT ' + @var9 + ';');
ALTER TABLE [OrderItems] DROP COLUMN [DirectDiscount];

DECLARE @var10 nvarchar(max);
SELECT @var10 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Carts]') AND [c].[name] = N'Version');
IF @var10 IS NOT NULL EXEC(N'ALTER TABLE [Carts] DROP CONSTRAINT ' + @var10 + ';');
ALTER TABLE [Carts] DROP COLUMN [Version];

DECLARE @var11 nvarchar(max);
SELECT @var11 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Orders]') AND [c].[name] = N'CouponId');
IF @var11 IS NOT NULL EXEC(N'ALTER TABLE [Orders] DROP CONSTRAINT ' + @var11 + ';');
ALTER TABLE [Orders] ALTER COLUMN [CouponId] bigint NULL;

ALTER TABLE [Orders] ADD [Total] AS ([Subtotal]-[CouponDiscount]+[DeliveryFee]) PERSISTED;

ALTER TABLE [OrderItems] ADD [LineTotal] AS ([UnitPrice]*[Quantity]) PERSISTED;

CREATE INDEX [IX_ProductRequests_ReviewedBy] ON [ProductRequests] ([ReviewedBy]);

CREATE UNIQUE INDEX [UX_ProductImages_Product] ON [ProductImages] ([ProductId]);

ALTER TABLE [Addresses] ADD CONSTRAINT [FK__Addresses__ZoneI__46E78A0C] FOREIGN KEY ([ZoneId]) REFERENCES [DeliveryZones] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [CartItems] ADD CONSTRAINT [FK__CartItems__Custo__6EF57B66] FOREIGN KEY ([CustomerId]) REFERENCES [Carts] ([CustomerId]) ON DELETE NO ACTION;

ALTER TABLE [CartItems] ADD CONSTRAINT [FK__CartItems__Produ__6FE99F9F] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [CouponUsages] ADD CONSTRAINT [FK_CouponUsages_Coupons_CouponId] FOREIGN KEY ([CouponId]) REFERENCES [Coupons] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [CouponUsages] ADD CONSTRAINT [FK_CouponUsages_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [OrderItems] ADD CONSTRAINT [FK__OrderItem__Order__2180FB33] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [OrderItems] ADD CONSTRAINT [FK__OrderItem__Produ__22751F6C] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [Orders] ADD CONSTRAINT [FK__Orders__CouponId__17036CC0] FOREIGN KEY ([CouponId]) REFERENCES [Coupons] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [Orders] ADD CONSTRAINT [FK__Orders__ZoneId__123EB7A3] FOREIGN KEY ([ZoneId]) REFERENCES [DeliveryZones] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [PrescriptionImages] ADD CONSTRAINT [FK__Prescript__Order__2B0A656D] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [ProductCategories] ADD CONSTRAINT [FK__ProductCa__Categ__6477ECF3] FOREIGN KEY ([CategoryId]) REFERENCES [Categories] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [ProductCategories] ADD CONSTRAINT [FK__ProductCa__Produ__6383C8BA] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [ProductImages] ADD CONSTRAINT [FK__ProductIm__Produ__6754599E] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [ProductRequestImages] ADD CONSTRAINT [FK__ProductRe__Reque__44CA3770] FOREIGN KEY ([RequestId]) REFERENCES [ProductRequests] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [ProductRequests] ADD CONSTRAINT [FK_ProductRequests_AspNetUsers_ReviewedBy] FOREIGN KEY ([ReviewedBy]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [ProductRequests] ADD CONSTRAINT [FK_ProductRequests_Orders] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [Products] ADD CONSTRAINT [FK__Products__BrandI__5AEE82B9] FOREIGN KEY ([BrandId]) REFERENCES [Brands] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [WishlistItems] ADD CONSTRAINT [FK_WishlistItems_AspNetUsers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION;

ALTER TABLE [WishlistItems] ADD CONSTRAINT [FK__WishlistI__Produ__73BA3083] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261205183940_SimplifyPharmacyModel', N'10.0.15');

COMMIT;
GO

