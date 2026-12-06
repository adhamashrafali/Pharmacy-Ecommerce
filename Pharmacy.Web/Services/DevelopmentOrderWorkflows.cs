using System.Text.Json;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;

namespace Pharmacy.Web.Services;

// UI simulation only. Registered exclusively in Development; no EF/BLL calls or persistence.
public sealed class DevelopmentOrderWorkflows(IPharmacyUiService service, UiText ui)
{
    public static List<CartLineVm> Snapshot(List<CartLineVm> lines) => JsonSerializer.Deserialize<List<CartLineVm>>(JsonSerializer.Serialize(lines))!;
    public CouponVm? Coupon(string? code) => service.State.Coupons.FirstOrDefault(c=>c.Code.Equals(code?.Trim(),StringComparison.OrdinalIgnoreCase));
    public string? CouponError(CouponVm? coupon, Guid customerId, decimal? subtotal, long? excludingOrder=null)
    {
        if(coupon==null||!coupon.IsActive||coupon.StartsAt>DateTime.UtcNow||coupon.EndsAt<DateTime.UtcNow)
            return ui.T("الكوبون غير صالح أو منتهي الصلاحية","Coupon is invalid or expired");
        var uses=service.State.CouponUsages.Where(u=>u.CouponId==coupon.Id&&u.OrderId!=excludingOrder&&u.State!=CouponUsageStates.Released).ToList();
        var own=uses.Count(u=>service.State.Orders.Any(o=>o.Id==u.OrderId&&o.CustomerId==customerId));
        if(uses.Count>=(coupon.GlobalLimit??int.MaxValue)||own>=(coupon.LimitPerCustomer??int.MaxValue)||subtotal<coupon.MinimumSubtotal)
            return ui.T("الكوبون غير متاح لهذا الإجمالي أو تجاوز حد الاستخدام","Coupon is not eligible for this subtotal or usage limit");
        return null;
    }
    public OrderVm Submit(OrderSubmissionVm model, Guid customerId, OrderType type, List<UploadPreviewVm> images)
    {
        var address=service.State.Addresses.Single(a=>a.Id==model.AddressId&&a.CustomerId==customerId);
        var zone=service.State.Zones.Single(z=>z.Id==address.ZoneId&&z.IsActive);
        var lines=type==OrderType.Normal?Snapshot(service.Cart().Lines):[];
        var coupon=Coupon(model.Coupon);
        var order=new OrderVm{Id=service.State.Orders.Select(o=>o.Id).DefaultIfEmpty(1000).Max()+1,CustomerId=customerId,OrderType=type,
            ShippingName=model.ShippingName,ShippingPhone=model.ShippingPhone,Address=address.Snapshot(),UnavailablePolicy=model.UnavailablePolicy,
            Lines=lines,ShippingZoneAr=zone.NameAr,ShippingZoneEn=zone.NameEn,PricingPending=type!=OrderType.Normal,DeliveryFee=zone.Value,CouponCodeSnapshot=coupon?.Code,
            CouponDiscount=type==OrderType.Normal?coupon?.CalculateDiscount(lines.Sum(l=>l.Total))??0:0};
        foreach(var image in images)DevelopmentUiImages.Assign(image,type==OrderType.Prescription?"prescriptions":"requests");
        if(type==OrderType.Prescription)order.PrescriptionImages=images;
        service.State.Orders.Add(order);
        if(type==OrderType.Manual)service.State.Requests.Add(new RequestVm{Id=service.State.Requests.Select(r=>r.Id).DefaultIfEmpty().Max()+1,
            OrderId=order.Id,Description=string.IsNullOrWhiteSpace(model.Description)?"Image-only product request / طلب منتج بالصور":model.Description.Trim(),Images=images});
        if(type==OrderType.Normal)service.State.Cart.Clear();
        // Deferred-price orders reserve/apply coupons only after a valid pharmacist calculation.
        if(coupon!=null&&type==OrderType.Normal)service.State.CouponUsages.Add(new CouponUsageVm{OrderId=order.Id,CouponId=coupon.Id,AppliedAmount=order.CouponDiscount});
        service.Save();return order;
    }
    public OrderReviewVm Review(OrderVm order)
    {
        return new(){Id=order.Id,Order=order,ZoneId=order.Address.ZoneId,RequestReviewNotes=service.State.Requests.FirstOrDefault(r=>r.OrderId==order.Id)?.ReviewNotes,
            Lines=order.Lines.Select(l=>new ReviewLineVm{OriginalProductId=l.Product.Id,ProductId=l.Product.Id,Quantity=l.Quantity,ReplacementReason=l.ReplacementReason}).ToList(),
            Catalog=service.State.Products,Zones=service.State.Zones};
    }
    public ReviewCalculationVm Calculate(OrderVm order, OrderReviewVm model)
    {
        var result=new ReviewCalculationVm();
        if(order.Status!=OrderStatus.PendingReview){result.Errors.Add(ui.T("الطلب مقفل للتعديل","This order is locked for editing"));return result;}
        var zone=service.State.Zones.FirstOrDefault(z=>z.Id==model.ZoneId&&z.IsActive);
        if(zone==null)result.Errors.Add(ui.T("اختر منطقة توصيل نشطة","Choose an active delivery zone"));else result.DeliveryFee=zone.Value;
        if(model.Lines.Count>50){result.Errors.Add(ui.T("عدد البنود أكبر من المسموح","Too many order lines"));return result;}
        var originals=order.Lines.ToDictionary(l=>l.Product.Id);
        if(order.OrderType==OrderType.Prescription && order.PrescriptionImages.Count==0)
            result.Errors.Add(ui.T("صور الوصفة مطلوبة لهذا الطلب","Prescription images are required for this order"));
        if(order.UnavailablePolicy==UnavailablePolicy.Cancel&&originals.Keys.Any(id=>!service.State.Products.Any(p=>p.Id==id&&p.IsActive&&p.IsAvailable)))
        {result.CancelRequired=true;return result;}
        foreach(var line in model.Lines)
        {
            if(line.Quantity<0){result.Errors.Add(ui.T("كمية غير صالحة","Invalid quantity"));continue;}
            if(line.OriginalProductId is long originalId)
            {
                if(!originals.ContainsKey(originalId)){result.Errors.Add(ui.T("البند الأصلي غير صالح","Invalid source order line"));continue;}
                var originalAvailable=service.State.Products.Any(p=>p.Id==originalId&&p.IsActive&&p.IsAvailable);
                if(!originalAvailable&&order.UnavailablePolicy==UnavailablePolicy.Remove)continue;
                if(line.Quantity==0||line.ProductId==0)continue;
                if(!originalAvailable && line.ProductId!=originalId && string.IsNullOrWhiteSpace(line.ReplacementReason))
                {result.Errors.Add(ui.T("وضح سبب اختيار البديل","Explain the selected replacement"));continue;}
                if(!originalAvailable&&line.ProductId==originalId)continue;
            }
            if(line.Quantity==0||line.ProductId==0)continue;
            var product=service.State.Products.FirstOrDefault(p=>p.Id==line.ProductId&&p.IsActive&&p.IsAvailable);
            if(product==null||line.Quantity>product.MaxOrderQuantity){result.Errors.Add(ui.T("راجع توفر المنتج والحد الأقصى للكمية","Check product availability and maximum quantity"));continue;}
            result.Lines.Add(new CartLineVm(product,line.Quantity){ReplacementReason=line.ReplacementReason});
        }
        if(result.Lines.GroupBy(l=>l.Product.Id).Any(g=>g.Sum(l=>(long)l.Quantity)>(originals.TryGetValue(g.Key,out var requested)?requested.Quantity:0)) && !model.CustomerConsentConfirmed)
            result.Errors.Add(ui.T("احصل على موافقة العميل على المنتجات أو الكميات الإضافية ثم أكد ذلك", "Obtain customer consent for added products or quantities and confirm it"));
        if(result.Lines.GroupBy(l=>l.Product.Id).Any(g=>g.Sum(l=>(long)l.Quantity)>int.MaxValue))
        {result.Errors.Add(ui.T("الكمية أكبر من المسموح", "Quantity exceeds the supported integer range"));result.Lines=[];return result;}
        result.Lines=result.Lines.GroupBy(l=>l.Product.Id).Select(g=>new CartLineVm(g.First().Product,g.Sum(l=>l.Quantity)){ReplacementReason=string.Join("; ",g.Select(l=>l.ReplacementReason).Where(r=>!string.IsNullOrWhiteSpace(r)))}).ToList();
        if(result.Lines.Any(l=>l.ReplacementReason?.Length>1000))result.Errors.Add(ui.T("سبب الاستبدال المدمج يتجاوز 1000 حرف", "Combined replacement reason exceeds 1000 characters"));
        if(result.Lines.Any(l=>l.Quantity>l.Product.MaxOrderQuantity))result.Errors.Add(ui.T("مجموع الكمية يتجاوز الحد","Combined quantity exceeds the product limit"));
        if(!model.RemoveCoupon&&!string.IsNullOrWhiteSpace(order.CouponCodeSnapshot))
        {
            var coupon=Coupon(order.CouponCodeSnapshot);var error=CouponError(coupon,order.CustomerId,result.Subtotal,order.Id);
            if(error!=null)result.Errors.Add(error+ui.T(". يمكنك إزالة الكوبون صراحةً.",". You may explicitly remove the coupon."));
            else result.CouponDiscount=coupon!.CalculateDiscount(result.Subtotal);
        }
        return result;
    }
    public void SaveReview(OrderVm order, OrderReviewVm model, ReviewCalculationVm calculation)
    {
        if(order.Status!=OrderStatus.PendingReview||calculation.Errors.Count>0)throw new InvalidOperationException("Invalid or locked order");
        if(calculation.CancelRequired){Cancel(order,ui.T("إلغاء وفق سياسة عدم توفر المنتج","Cancelled under unavailable-product policy"));return;}
        order.Lines=Snapshot(calculation.Lines);order.CouponDiscount=calculation.CouponDiscount;order.DeliveryFee=calculation.DeliveryFee;
        order.Address.ZoneId=model.ZoneId;order.PricingPending=false;order.UpdatedAt=DateTime.UtcNow;
        var zone=service.State.Zones.Single(z=>z.Id==model.ZoneId);
        order.ShippingZoneAr=zone.NameAr;order.ShippingZoneEn=zone.NameEn;
        foreach(var request in service.State.Requests.Where(r=>r.OrderId==order.Id))request.ReviewNotes=model.RequestReviewNotes;
        ReleaseCoupon(order.Id);
        if(model.RemoveCoupon)order.CouponCodeSnapshot=null;
        if(Coupon(order.CouponCodeSnapshot) is CouponVm coupon)
        {
            service.State.CouponUsages.RemoveAll(u=>u.OrderId==order.Id);
            service.State.CouponUsages.Add(new CouponUsageVm{OrderId=order.Id,CouponId=coupon.Id,AppliedAmount=calculation.CouponDiscount});
        }
        service.Save();
    }
    public void Approve(OrderVm order, OrderReviewVm model, ReviewCalculationVm calculation, Guid reviewer)
    {
        if(order.Status!=OrderStatus.PendingReview||calculation.Errors.Count>0)throw new InvalidOperationException("Invalid or locked order");
        if(calculation.CancelRequired){Cancel(order,ui.T("إلغاء وفق سياسة عدم توفر المنتج","Cancelled under unavailable-product policy"),reviewer);return;}
        if(calculation.Lines.Count==0)throw new InvalidOperationException("Cannot approve an empty order");
        SaveReview(order,model,calculation);
        order.ReviewedBy=reviewer;order.ReviewedAt=DateTime.UtcNow;
        order.UpdatedAt=DateTime.UtcNow;order.Status=OrderStatus.Preparing;order.ConfirmedAt=DateTime.UtcNow;
        foreach(var request in service.State.Requests.Where(r=>r.OrderId==order.Id))
        {request.Status=ProductRequestStatus.Approved;request.ReviewedBy=reviewer;request.ReviewedAt=order.ReviewedAt;request.ReviewNotes=model.RequestReviewNotes;}
        service.Save();
    }
    public void Cancel(OrderVm order,string reason,Guid? reviewer=null)
    {
        order.UpdatedAt=DateTime.UtcNow;order.Status=OrderStatus.Cancelled;order.CancellationReason=reason;
        if(reviewer.HasValue){order.ReviewedBy=reviewer;order.ReviewedAt=DateTime.UtcNow;}
        ReleaseCoupon(order.Id);
        foreach(var request in service.State.Requests.Where(r=>r.OrderId==order.Id))
        {request.Status=ProductRequestStatus.Rejected;request.ReviewNotes=reason;if(reviewer.HasValue){request.ReviewedBy=reviewer;request.ReviewedAt=DateTime.UtcNow;}}
        service.Save();
    }
    private void ReleaseCoupon(long id){foreach(var usage in service.State.CouponUsages.Where(u=>u.OrderId==id)){usage.State=CouponUsageStates.Released;usage.UpdatedAt=DateTime.UtcNow;}}
}
