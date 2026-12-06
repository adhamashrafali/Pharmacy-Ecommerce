using Pharmacy.DAL.Enums;
namespace Pharmacy.Web.Models;

public sealed class UiText(IHttpContextAccessor accessor)
{
    public bool Arabic => accessor.HttpContext?.Request.Cookies["pharma-language"] != "en";
    public string T(string ar, string en) => Arabic ? ar : en;
    public string Money(decimal? amount) => amount.HasValue ? Money(amount.Value) : T("بانتظار حساب الصيدلي", "Pending pharmacist calculation");
    public string Money(decimal amount) => $"{amount:0.00} {T("ج.م", "EGP")}";
    public string Status(OrderStatus status) => Label(status);
    public string Status(ProductRequestStatus status) => Label(status);
    public string Policy(UnavailablePolicy value) => Label(value);
    public string Label(Enum value) => value switch {
        OrderStatus.PendingReview => T("قيد المراجعة", "Awaiting review"),
        OrderStatus.Preparing => T("قيد التجهيز", "Preparing"),
        OrderStatus.OutForDelivery => T("في الطريق", "Out for delivery"),
        OrderStatus.Delivered => T("تم التوصيل", "Delivered"),
        OrderStatus.Returned => T("مرتجع", "Returned"),
        OrderStatus.Cancelled => T("ملغي", "Cancelled"),
        OrderType.Normal => T("عادي", "Normal"), OrderType.Prescription => T("وصفة طبية", "Prescription"), OrderType.Manual => T("يدوي", "Manual"),
        UnavailablePolicy.Replace => T("استبدال المنتج", "Replace item"), UnavailablePolicy.Remove => T("حذف المنتج", "Remove item"), UnavailablePolicy.Cancel => T("إلغاء الطلب", "Cancel order"),
        DiscountType.Percent => T("نسبة مئوية", "Percentage"), DiscountType.Fixed => T("مبلغ ثابت", "Fixed amount"),
        ProductRequestStatus.Pending => T("قيد الانتظار", "Pending"), ProductRequestStatus.Approved => T("مقبول", "Approved"), ProductRequestStatus.Rejected => T("مرفوض", "Rejected"),
        _ => T("غير معروف", "Unknown") };
    public string UsageState(string state) => state switch { CouponUsageStates.Reserved => T("محجوز", "Reserved"), CouponUsageStates.Used => T("مستخدم", "Used"), CouponUsageStates.Released => T("محرر", "Released"), _ => T("غير معروف", "Unknown") };
    public string UserRole(string role) => role switch { Pharmacy.DAL.Entities.AppRoles.Admin => T("المدير","Admin"), Pharmacy.DAL.Entities.AppRoles.Customer => T("العميل","Customer"), Pharmacy.DAL.Entities.AppRoles.Pharmacist => T("الصيدلي","Pharmacist"), Pharmacy.DAL.Entities.AppRoles.Driver => T("السائق","Driver"), _ => T("غير معروف","Unknown") };
    public string Role(string role) => role switch { "Admin" => T("لوحة تحكم المدير","Admin dashboard"), "Pharmacist" => T("مساحة الصيدلي","Pharmacist workspace"), _ => T("مساحة السائق","Driver workspace") };
    public string Section(string section) => section switch { "Categories" => T("الأقسام","Categories"), "Brands" => T("العلامات التجارية","Brands"), "DeliveryZones" => T("مناطق التوصيل","Delivery zones"), "Coupons" => T("الكوبونات","Coupons"), _ => section };
}
