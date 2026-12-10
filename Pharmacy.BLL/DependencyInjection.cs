using Microsoft.Extensions.DependencyInjection;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Services;
namespace Pharmacy.BLL;

public static class DependencyInjection
{
    public static IServiceCollection AddPharmacyBusinessServices(this IServiceCollection services)
    {
        services.AddOptions();
        services.AddScoped<IAuthenticationService, AuthenticationService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IReferenceDataService, ReferenceDataService>();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<IWishlistService, WishlistService>();
        services.AddScoped<IAddressService, AddressService>();
        services.AddScoped<ICouponService, CouponService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IOrderReviewService, OrderReviewService>();
        services.AddScoped<IDeliveryService, DeliveryService>();
        services.AddScoped<ImageService>();
        services.AddScoped<IImageService>(sp => sp.GetRequiredService<ImageService>());
        services.AddScoped<IProductRequestService, ProductRequestService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IReportService, ReportService>();
        return services;
    }
}



//using Microsoft.Extensions.DependencyInjection;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.BLL.Services;
//namespace Pharmacy.BLL;

//public static class DependencyInjection
//{
//    public static IServiceCollection AddPharmacyBusinessServices(this IServiceCollection services)
//    {
//        services.AddScoped<IAuthenticationService, AuthenticationService>();
//        services.AddScoped<IUserService, UserService>();
//        services.AddScoped<ICatalogService, CatalogService>();
//        services.AddScoped<IReferenceDataService, ReferenceDataService>();
//        services.AddScoped<ICartService, CartService>();
//        services.AddScoped<IWishlistService, WishlistService>();
//        services.AddScoped<IAddressService, AddressService>();
//        services.AddScoped<ICouponService, CouponService>();
//        services.AddScoped<IOrderService, OrderService>();
//        services.AddScoped<IOrderReviewService, OrderReviewService>();
//        services.AddScoped<IDeliveryService, DeliveryService>();
//        services.AddScoped<IImageService, ImageService>();
//        services.AddScoped<IProductRequestService, ProductRequestService>();
//        services.AddScoped<IDashboardService, DashboardService>();
//        services.AddScoped<IReportService, ReportService>();
//        return services;
//    }
//}
