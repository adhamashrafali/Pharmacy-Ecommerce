-- READ ONLY: run against a restored copy of the init baseline BEFORE migration.
SELECT * FROM dbo.__EFMigrationsHistory;
SELECT ProductId,COUNT(*) AS ImageCount FROM dbo.ProductImages GROUP BY ProductId HAVING COUNT(*)>1;
SELECT Id,DirectDiscount,Total FROM dbo.Orders WHERE COALESCE(DirectDiscount,0)<>0;
SELECT Id,OrderId,DirectDiscount,CouponDiscount,LineTotal FROM dbo.OrderItems WHERE COALESCE(DirectDiscount,0)<>0 OR COALESCE(CouponDiscount,0)<>0;
SELECT Id,ReviewedBy,ApplicationUserId FROM dbo.ProductRequests WHERE ReviewedBy IS NOT NULL AND ApplicationUserId IS NOT NULL AND ReviewedBy<>ApplicationUserId;
SELECT r.Id,r.ReviewedBy,r.ApplicationUserId FROM dbo.ProductRequests r WHERE COALESCE(r.ReviewedBy,r.ApplicationUserId) IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.AspNetUsers u WHERE u.Id=COALESCE(r.ReviewedBy,r.ApplicationUserId));
SELECT OBJECT_SCHEMA_NAME(d.referencing_id) AS ReferencingSchema,OBJECT_NAME(d.referencing_id) AS ReferencingObject,d.* FROM sys.sql_expression_dependencies d WHERE d.referenced_id IN (OBJECT_ID(N'dbo.Orders'),OBJECT_ID(N'dbo.OrderItems'),OBJECT_ID(N'dbo.Products'),OBJECT_ID(N'dbo.Carts'),OBJECT_ID(N'dbo.ProductRequests'),OBJECT_ID(N'dbo.ProductImages'),OBJECT_ID(N'dbo.CustomerOrderCounts'),OBJECT_ID(N'dbo.DriverOrders'));
SELECT name,type_desc,OBJECT_DEFINITION(object_id) AS Definition FROM sys.objects WHERE name IN ('TR_Orders_Locked','TR_OrderItems_Locked','CustomerOrderCounts','DriverOrders');
SELECT OBJECT_NAME(parent_object_id) AS TableName,name,definition FROM sys.check_constraints;
SELECT OBJECT_NAME(i.object_id) AS TableName,i.name,i.is_unique,i.filter_definition,c.name AS ColumnName FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id=ic.object_id AND i.index_id=ic.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id IN (OBJECT_ID(N'dbo.Orders'),OBJECT_ID(N'dbo.OrderItems'),OBJECT_ID(N'dbo.ProductImages'));
SELECT Status,COUNT(*) AS Orders FROM dbo.Orders GROUP BY Status;
SELECT COLUMN_NAME,DATA_TYPE,CHARACTER_MAXIMUM_LENGTH FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME='Orders' AND COLUMN_NAME='Status';
-- Also review dynamic SQL, external reports, jobs and cross-database dependencies.
