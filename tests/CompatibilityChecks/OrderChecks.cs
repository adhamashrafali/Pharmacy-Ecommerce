using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Pharmacy.BLL;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Storage;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using SkiaSharp;

internal static class OrderChecks
{
    public static async Task RunAsync()
    {
        var serverConnection = Environment.GetEnvironmentVariable("PHARMACY_TEST_SQL")
            ?? throw new InvalidOperationException("Set PHARMACY_TEST_SQL to a SQL Server test connection with database creation permission.");
        var connection = new SqlConnectionStringBuilder(serverConnection) { InitialCatalog = $"PharmacyOrderChecks_{Guid.NewGuid():N}" };
        var storage = new TestStorage();
        var failure = new OrderInsertFailure();
        var responseFailure = new OrderResponseFailure();
        var services = new ServiceCollection();
        services.AddLogging().AddDbContext<PharmacyDbContext>(o => o.UseSqlServer(connection.ConnectionString).AddInterceptors(failure, responseFailure));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<PharmacyDbContext>();
        services.AddSingleton<IPrivateImageStorage>(storage);
        services.AddSingleton<IFileStorage>(storage);
        services.AddPharmacyBusinessServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<PharmacyDbContext>();

        try
        {
            await db.Database.EnsureCreatedAsync();
            await RunScenariosAsync(sp, db, storage, failure, responseFailure);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task RunScenariosAsync(IServiceProvider sp, PharmacyDbContext db, TestStorage storage,
        OrderInsertFailure failure, OrderResponseFailure responseFailure)
    {
        var checks = 0;
        void Check(bool condition, string scenario)
        {
            if (!condition) throw new InvalidOperationException(scenario);
            checks++;
        }

        async Task Reject(Func<Task> action, BusinessError expected, string scenario)
        {
            try { await action(); }
            catch (BusinessException ex) when (ex.Error == expected)
            {
                Check(true, scenario);
                db.ChangeTracker.Clear();
                return;
            }
            throw new InvalidOperationException(scenario);
        }

        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in new[] { AppRoles.Customer, AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Driver })
            Check((await roleManager.CreateAsync(new IdentityRole<Guid>(role))).Succeeded, $"Create {role} role");
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        async Task<ActorDto> UserAsync(string name, string role)
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(), FirstName = name, LastName = "Test", UserName = $"{name}@example.test",
                Email = $"{name}@example.test", IsActive = true, PhoneNumber = "01012345678", PhoneNumberConfirmed = true
            };
            Check((await users.CreateAsync(user)).Succeeded && (await users.AddToRoleAsync(user, role)).Succeeded, $"Create {name} user");
            return new ActorDto(user.Id, role);
        }

        var customer = await UserAsync("Customer", AppRoles.Customer);
        var other = await UserAsync("Other", AppRoles.Customer);
        var admin = await UserAsync("Admin", AppRoles.Admin);
        var pharmacist = await UserAsync("Pharmacist", AppRoles.Pharmacist);
        var driver = await UserAsync("Driver", AppRoles.Driver);
        var zone = new DeliveryZone { NameAr = "Zone", NameEn = "Zone", Fee = 15, IsActive = true };
        var first = new Product { NameAr = "First", NameEn = "First", IsActive = true, IsAvailable = true, Price = 40, MaxOrderQuantity = 4 };
        var second = new Product { NameAr = "Second", NameEn = "Second", IsActive = true, IsAvailable = true, Price = 55 };
        db.AddRange(zone, first, second, new Coupon
        {
            Code = "ORDER10", DiscountType = DiscountType.Percent, DiscountValue = 10, IsActive = true, GlobalLimit = 2
        });
        await db.SaveChangesAsync();
        var addresses = sp.GetRequiredService<IAddressService>();
        var addressInput = new AddressInputDto("Home", zone.Id, "Cairo", "Cairo", null, "Main", "3",
            null, null, null, null, 30m, 31m, true);
        var address = await addresses.CreateAsync(customer, addressInput);
        var otherAddress = await addresses.CreateAsync(other, addressInput);
        var wishlist = sp.GetRequiredService<IWishlistService>();
        Check((await wishlist.GetAsync(customer)).Products.Count == 0, "Customer starts with an empty wishlist");
        Check((await wishlist.ToggleAsync(customer, first.Id)).Products.Single().Id == first.Id, "Wishlist persists a product");
        db.ChangeTracker.Clear();
        Check((await wishlist.GetAsync(customer)).Products.Count == 1 && (await wishlist.GetAsync(other)).Products.Count == 0,
            "Wishlist queries remain scoped to the authenticated customer");
        Check((await wishlist.ToggleAsync(customer, first.Id)).Products.Count == 0, "Wishlist removes the saved product");
        var cart = sp.GetRequiredService<ICartService>();
        var orders = sp.GetRequiredService<IOrderService>();
        var review = sp.GetRequiredService<IOrderReviewService>();
        var attachments = sp.GetRequiredService<IImageService>();
        var delivery = sp.GetRequiredService<IDeliveryService>();
        using var bitmap = new SKBitmap(2, 2);
        bitmap.Erase(SKColors.White);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var png = encoded.ToArray();
        var upload = new UploadDto("prescription.png", "image/png", png);
        SubmitOrderDto Normal(string? coupon = null, UnavailablePolicy policy = UnavailablePolicy.Replace) =>
            new(Guid.NewGuid(), OrderType.Normal, address.Id, "Customer", "01012345678", policy, coupon, null, []);
        SubmitOrderDto Prescription(params UploadDto[] files) => Normal() with { OrderType = OrderType.Prescription, Images = files };
        ReviewOrderDto Edit(bool consent, params ReviewItemInputDto[] lines) => new(zone.Id, false, consent, null, lines);
        async Task SetAvailableAsync(bool available) =>
            await db.Products.Where(p => p.Id == first.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsAvailable, available));

        await Reject(() => orders.SubmitAsync(customer, Normal()), BusinessError.Validation, "Empty cart rejected");
        await cart.AddAsync(customer, new CartItemInputDto(first.Id, 2));
        await Reject(() => orders.SubmitAsync(customer, Normal() with { AddressId = otherAddress.Id }),
            BusinessError.Validation, "Cross-owner address rejected");
        await SetAvailableAsync(false);
        await Reject(() => orders.SubmitAsync(customer, Normal()), BusinessError.Validation, "Unavailable checkout rejected");
        await SetAvailableAsync(true);
        await Reject(() => orders.SubmitAsync(customer, Normal("INVALID")), BusinessError.Validation, "Invalid coupon rejected");
        Check((await cart.GetAsync(customer)).Lines.Count == 1, "Cart remains after failed checkout");
        var submission = Normal();
        var normal = await orders.SubmitAsync(customer, submission);
        Check(normal.Status == OrderStatus.PendingReview && normal.Subtotal == 80 && normal.Total == 95 &&
            normal.CouponDiscount == 0 && normal.Items.Single().LineTotal == 80, "Normal checkout, computed totals and shipping");
        Check((await cart.GetAsync(customer)).Lines.Count == 0, "Cart cleared after checkout");
        Check((await orders.SubmitAsync(customer, submission)).Id == normal.Id, "Idempotent checkout retry");
        await Reject(() => orders.GetAsync(other, normal.Id), BusinessError.NotFound, "Cross-owner order lookup rejected");
        Check((await orders.SearchAsync(other, new OrderFilterDto(CustomerId: customer.UserId))).Total == 0, "Search cannot widen owner scope");
        Check((await orders.SearchAsync(admin, new OrderFilterDto(Status: OrderStatus.PendingReview, Search: normal.Id.ToString()))).Total == 1,
            "Staff filters and paging");

        await cart.AddAsync(customer, new CartItemInputDto(first.Id, 1));
        var discountOrder = await orders.SubmitAsync(customer, Normal("ORDER10"));
        Check(discountOrder.CouponDiscount == 4 && discountOrder.Total == 51 &&
            await db.CouponUsages.AnyAsync(u => u.OrderId == discountOrder.Id && u.State == "Reserved"), "Checkout reserves coupon");
        await orders.CancelAsync(customer, discountOrder.Id, "Changed my mind");
        Check((await orders.GetAsync(customer, discountOrder.Id)).CancellationReason == "Changed my mind" &&
            await db.CouponUsages.AnyAsync(u => u.OrderId == discountOrder.Id && u.State == "Released"), "Cancellation releases coupon");

        await Reject(() => orders.SubmitAsync(customer, Prescription(upload with { FileName = "bad.jpg" })),
            BusinessError.Validation, "Invalid image extension rejected");
        await Reject(() => orders.SubmitAsync(customer, Prescription(upload with { Content = [1, 2, 3] })),
            BusinessError.Validation, "Invalid image content rejected");
        var requests = sp.GetRequiredService<IProductRequestService>();
        SubmitOrderDto Manual(params UploadDto[] files) => Normal("ORDER10") with
        {
            OrderType = OrderType.Manual, Images = files, Description = "Requested products"
        };
        await Reject(() => orders.SubmitAsync(customer, Manual()), BusinessError.Validation, "Manual checkout requires an image");
        await Reject(() => orders.SubmitAsync(customer, Manual(upload with { ContentType = "image/jpeg" })),
            BusinessError.Validation, "Manual images use the prescription content-type validation");
        await Reject(() => orders.SubmitAsync(other, Manual(upload)), BusinessError.Validation, "Manual checkout rejects a foreign address");
        var singleManual = await orders.SubmitAsync(customer, Manual(upload));
        Check(singleManual.Requests.Single().Images.Count == 1, "Manual checkout accepts one image");
        var manualInput = Manual(upload, upload);
        var manual = await orders.SubmitAsync(customer, manualInput);
        var request = manual.Requests.Single();
        Check(manual.Status == OrderStatus.PendingReview && manual.CustomerId == customer.UserId &&
            manual.Items.Count == 0 && manual.PrescriptionImages.Count == 0 && manual.Total is null &&
            request.OrderId == manual.Id && request.Images.Select(i => i.Id).Distinct().Count() == 2,
            "One pending manual order and one linked request contain both images");
        Check((await orders.SubmitAsync(customer, manualInput)).Requests.Single().Id == request.Id,
            "Replaying manual checkout does not create a new request or order");
        Check((await requests.SearchAsync(customer)).Items.Any(r => r.Id == request.Id) &&
            !(await requests.SearchAsync(other)).Items.Any(r => r.Id == request.Id), "Manual requests appear only in the owner's history");
        var details = await requests.GetForStaffAsync(admin, request.Id);
        Check(details.Shipping == manual.Shipping && details.OrderStatus == OrderStatus.PendingReview &&
            details.Request.Images.Count == 2, "Staff details expose the delivery snapshot and both images");
        Check((await attachments.ReadRequestAsync(admin, request.Id, request.Images[0].Id)).Content.SequenceEqual(png),
            "Staff can read a linked request image");
        await Reject(() => attachments.ReadRequestAsync(other, request.Id, request.Images[0].Id),
            BusinessError.NotFound, "Another customer cannot read linked request images");
        await Reject(() => requests.ReviewAsync(admin, request.Id, ProductRequestStatus.Approved, null),
            BusinessError.InvalidState, "Linked requests cannot bypass the order editor");
        var legacy = await requests.SubmitAsync(customer, new SubmitManualRequestDto("Legacy standalone request", []));
        Check(legacy.OrderId is null && (await requests.ReviewAsync(admin, legacy.Id, ProductRequestStatus.Approved, null)).Status ==
            ProductRequestStatus.Approved, "Legacy standalone request review remains available");
        var manualReview = Edit(true, new ReviewItemInputDto(null, first.Id, 2, null),
            new ReviewItemInputDto(null, second.Id, 1, null));
        async Task<OrderDto?> TryApproveManualAsync(ActorDto staff)
        {
            await using var scope = sp.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
            try
            {
                return await scope.ServiceProvider.GetRequiredService<IOrderReviewService>()
                    .ApproveAsync(staff, manual.Id, manualReview);
            }
            catch (BusinessException ex) when (ex.Error == BusinessError.InvalidState) { return null; }
        }

        var approvals = await Task.WhenAll(TryApproveManualAsync(admin), TryApproveManualAsync(pharmacist));
        var reviewed = approvals.OfType<OrderDto>().Single();
        Check(approvals.Count(o => o is null) == 1 && reviewed.Id == manual.Id &&
            reviewed.Status == OrderStatus.Preparing && reviewed.Items.Count == 2 && reviewed.Total == 136.50m &&
            reviewed.Requests.Single().Status == ProductRequestStatus.Approved, "Concurrent review approves once using shared pricing");
        await review.RejectAsync(admin, singleManual.Id, "Test reason");
        var rejectedManual = await orders.GetAsync(customer, singleManual.Id);
        Check(rejectedManual.Status == OrderStatus.Cancelled && rejectedManual.Requests.Single().Status == ProductRequestStatus.Rejected,
            "Rejecting the order updates its linked request");

        var prescription = await orders.SubmitAsync(customer, Prescription(upload));
        Check(prescription.PrescriptionImages.Count == 1 && prescription.Items.Count == 0 && prescription.Total is null, "One-image prescription");
        var multi = await orders.SubmitAsync(customer, Prescription(upload, upload));
        Check(multi.PrescriptionImages.Count == 2 && multi.PrescriptionImages.Select(i => i.Id).Distinct().Count() == 2, "Multiple images");
        var imageId = multi.PrescriptionImages[0].Id;
        foreach (var actor in new[] { customer, admin, pharmacist })
            Check((await attachments.ReadPrescriptionAsync(actor, multi.Id, imageId)).Content.SequenceEqual(png), "Authorized image read");
        await Reject(() => attachments.ReadPrescriptionAsync(other, multi.Id, imageId), BusinessError.NotFound, "Cross-owner image denied");
        await Reject(() => attachments.ReadPrescriptionAsync(driver, multi.Id, imageId), BusinessError.Forbidden, "Driver image access denied");
        await Reject(() => review.ApproveAsync(admin, prescription.Id, Edit(true)), BusinessError.Validation, "Empty approval rejected");
        await Reject(() => review.SaveAsync(admin, prescription.Id, Edit(false, new ReviewItemInputDto(null, first.Id, 1, null))),
            BusinessError.Validation, "Added products require consent");

        var edited = await review.SaveAsync(admin, prescription.Id, Edit(true,
            new ReviewItemInputDto(null, first.Id, 1, null), new ReviewItemInputDto(null, first.Id, 2, null)));
        Check(edited.Items.Single().Quantity == 3 && edited.Total == 135, "Admin add and merge duplicate products");
        await Reject(() => review.SaveAsync(pharmacist, prescription.Id, Edit(true, new ReviewItemInputDto(first.Id, first.Id, 5, null))),
            BusinessError.Validation, "Quantity limit enforced");
        edited = await review.SaveAsync(pharmacist, prescription.Id, Edit(true,
            new ReviewItemInputDto(first.Id, first.Id, 2, null), new ReviewItemInputDto(null, second.Id, 1, null)));
        Check(edited.Items.Count == 2 && edited.Subtotal == 135 && edited.Total == 150, "Pharmacist adds products and updates quantity");
        var approved = await review.ApproveAsync(pharmacist, prescription.Id, Edit(false, new ReviewItemInputDto(first.Id, first.Id, 2, null)));
        Check(approved.Status == OrderStatus.Preparing && approved.Items.Count == 1 && approved.ConfirmedAt.HasValue &&
            approved.ReviewedBy == pharmacist.UserId && approved.Total == 95, "Remove line, approve and lock prices");
        await Reject(() => review.SaveAsync(admin, prescription.Id, Edit(false)), BusinessError.InvalidState, "Preparing order locked");
        await Reject(() => orders.CancelAsync(customer, prescription.Id, null), BusinessError.InvalidState, "Customer cannot cancel Preparing");
        await Reject(() => delivery.AssignAsync(admin, multi.Id, driver.UserId), BusinessError.InvalidState, "Pending order cannot be dispatched");
        Check((await delivery.AssignAsync(admin, prescription.Id, driver.UserId)).Status == OrderStatus.OutForDelivery, "Driver assignment");
        Check((await orders.GetAsync(driver, prescription.Id)).PrescriptionImages.Count == 0, "Driver order DTO omits private attachments");
        Check((await delivery.CompleteAsync(driver, prescription.Id, new CompleteDeliveryDto(OrderStatus.Delivered, true))).Status ==
            OrderStatus.Delivered, "Delivery completion");
        await Reject(() => orders.CancelAsync(admin, prescription.Id, "Late cancellation"), BusinessError.InvalidState, "Delivered order cannot cancel");

        await cart.AddAsync(customer, new CartItemInputDto(first.Id, 1));
        var removable = await orders.SubmitAsync(customer, Normal(policy: UnavailablePolicy.Remove));
        await cart.AddAsync(customer, new CartItemInputDto(first.Id, 1));
        var cancel = await orders.SubmitAsync(customer, Normal(policy: UnavailablePolicy.Cancel));
        await SetAvailableAsync(false);
        var replacement = await review.SaveAsync(admin, normal.Id, Edit(true, new ReviewItemInputDto(first.Id, second.Id, 2, "Stock unavailable")));
        Check(replacement.Items.Single().ReplacementReason == "Stock unavailable" && replacement.Total == 125, "Unavailable product replacement");
        var removed = await review.SaveAsync(pharmacist, removable.Id, Edit(false, new ReviewItemInputDto(first.Id, first.Id, 1, null)));
        Check(removed.Items.Count == 0 && removed.Subtotal == 0, "Remove unavailable items");
        Check((await review.ApproveAsync(admin, cancel.Id, Edit(false))).Status == OrderStatus.Cancelled, "Cancel policy");
        await db.Users.Where(u => u.Id == pharmacist.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        db.ChangeTracker.Clear();
        await Reject(() => review.GetAsync(pharmacist, multi.Id), BusinessError.Forbidden, "Inactive staff rejected");

        var before = await db.Orders.CountAsync();
        var keys = storage.Objects.Count;
        storage.FailAfter = 1;
        try
        {
            await orders.SubmitAsync(customer, Manual(upload, upload));
            throw new InvalidOperationException("Expected storage failure");
        }
        catch (IOException) { db.ChangeTracker.Clear(); }
        finally { storage.FailAfter = null; }
        Check(await db.Orders.CountAsync() == before && storage.Objects.Count == keys, "Partial storage failure clears staged files");

        failure.Enabled = true;
        try
        {
            await orders.SubmitAsync(customer, Prescription(upload));
            throw new InvalidOperationException("Expected database failure");
        }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); }
        finally { failure.Enabled = false; }
        Check(await db.Orders.CountAsync() == before && storage.Objects.Count == keys, "Database failure rolls back order and removes staged files");

        responseFailure.Enabled = true;
        var retry = Prescription(upload);
        try
        {
            await orders.SubmitAsync(customer, retry);
            throw new InvalidOperationException("Expected response-loading failure");
        }
        catch (IOException) { db.ChangeTracker.Clear(); }
        finally { responseFailure.Enabled = false; }
        Check(await db.Orders.CountAsync() == before + 1 && storage.Objects.Count == keys + 1,
            "Response-loading failure preserves committed order and attachment");
        var recovered = await orders.SubmitAsync(customer, retry);
        Check(recovered.PrescriptionImages.Count == 1 && storage.Objects.Count == keys + 1, "Retry after response-loading failure stays idempotent");

        Console.WriteLine($"PASS: {checks} SQL Server order, review, delivery, and attachment assertions.");
    }

    private sealed class OrderInsertFailure : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && eventData.Context!.ChangeTracker.Entries<Order>().Any(e => e.State == EntityState.Added))
                throw new DbUpdateException("Simulated database write failure.");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class OrderResponseFailure : DbCommandInterceptor
    {
        public bool Enabled { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && command.Transaction is null && command.CommandText.Contains("FROM [Orders]", StringComparison.Ordinal))
                throw new IOException("Simulated response query failure.");
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class TestStorage : IPrivateImageStorage, IFileStorage
    {
        public Dictionary<string, byte[]> Objects { get; } = [];
        public int? FailAfter { get; set; }

        public Task<string> PutAsync(byte[] content, string extension, CancellationToken cancellationToken = default)
        {
            if (FailAfter == 0) throw new IOException("Simulated storage failure.");
            if (FailAfter.HasValue) FailAfter--;
            var key = $"{Guid.NewGuid():N}.{extension}";
            Objects.Add(key, content);
            return Task.FromResult(key);
        }

        public Task<byte[]> ReadAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(Objects[key]);

        public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            Objects.Remove(key);
            return Task.CompletedTask;
        }

        Task<string> IFileStorage.SaveAsync(string folder, string fileName, string contentType, byte[] content, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        Task<(byte[] Content, string ContentType)> IFileStorage.ReadAsync(string objectKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
