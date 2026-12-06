using System.Security.Claims;
using Pharmacy.DAL.Entities;
using System.Text.Json;
using Pharmacy.Web.Models;

namespace Pharmacy.Web.Services;

// Replace this presentation-only adapter with BLL-backed implementations.
public interface IPharmacyUiService
{
    DemoState State { get; }
    IReadOnlyList<CategoryVm> Categories { get; }
    CartVm Cart();
    string BrandName(int? id);
    void Save(string? activity = null);
}
// Shared development fixtures allow separate role logins to collaborate; baskets remain owner-scoped.
public sealed class DevelopmentUiStore
{
    private readonly object gate = new();
    private DemoState? shared;
    private readonly Dictionary<Guid, Dictionary<long,int>> carts = [];
    private readonly Dictionary<Guid, List<long>> wishes = [];
    public DemoState For(Guid id, Func<DemoState> seed)
    {
        lock(gate)
        {
            shared ??= seed();
            if(!carts.ContainsKey(id)) carts[id]=[];
            if(!wishes.ContainsKey(id)) wishes[id]=[];
            return new DemoState { Products=shared.Products,Addresses=shared.Addresses,Orders=shared.Orders,Requests=shared.Requests,Brands=shared.Brands,Categories=shared.Categories,Zones=shared.Zones,Coupons=shared.Coupons,CouponUsages=shared.CouponUsages,Cart=carts[id],Wishlist=wishes[id] };
        }
    }
}
public sealed class MockPharmacy(IHttpContextAccessor accessor, IServiceProvider services) : IPharmacyUiService
{
    private DemoState? state;
    private ISession Session => accessor.HttpContext!.Session;
    public DemoState State => state ??= services.GetService<DevelopmentUiStore>()?.For(Guid.TryParse(accessor.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:Guid.Empty,Seed) ?? JsonSerializer.Deserialize<DemoState>(Session.GetString("pharmacare-roles-v3") ?? "null") ?? Seed();
    private static readonly CategoryVm[] SeedCategories = [new(){Id=1,NameAr="الأدوية",NameEn="Medicines",Symbol="✚"},new(){Id=2,NameAr="الفيتامينات والمكملات",NameEn="Vitamins & supplements",Symbol="◈"},new(){Id=3,NameAr="العناية الشخصية",NameEn="Personal care",Symbol="❋"},new(){Id=4,NameAr="الأم والطفل",NameEn="Mother & baby",Symbol="♡"},new(){Id=5,NameAr="الأجهزة الطبية",NameEn="Medical devices",Symbol="⌁"}];
    public IReadOnlyList<CategoryVm> Categories => State.Categories.Where(c=>c.IsActive).ToList();
    public string BrandName(int? id) => State.Brands.FirstOrDefault(b=>b.Id==id)?.Name ?? "—";
    public CartVm Cart() => new() { Lines = State.Cart.Where(x => State.Products.Any(p => p.Id == x.Key)).Select(x => new CartLineVm(State.Products.First(p => p.Id == x.Key), x.Value)).ToList() };
    public void Save(string? activity = null)
    {
        if(services.GetService<DevelopmentUiStore>()==null) Session.SetString("pharmacare-roles-v3", JsonSerializer.Serialize(State));
    }
    private DemoState Seed()
    {
        var products = new List<ProductVm>
        {
            new(){Id=1,NameAr="بانادول أدفانس",NameEn="Panadol Advance",CategoryIds=[1],BrandId=1,MaxOrderQuantity=10,Price=50,Color="#1765a0",Pack="24"},
            new(){Id=2,NameAr="فيتامين سي 1000 مجم",NameEn="Vitamin C 1000 mg",CategoryIds=[2],BrandId=2,Price=120,Color="#db9b30",Pack="30"},
            new(){Id=3,NameAr="سيرافي مرطب للبشرة",NameEn="CeraVe Moisturising Cream",CategoryIds=[3],BrandId=3,Price=260,Color="#338eb3",Pack="50 ml"},
            new(){Id=4,NameAr="أوميجا 3",NameEn="Omega 3",CategoryIds=[2],BrandId=2,Price=180,Color="#a6aa39",Pack="60"},
            new(){Id=5,NameAr="كلاريتين",NameEn="Claritine",CategoryIds=[1],BrandId=4,Price=45,Color="#2997a0",Pack="10"},
            new(){Id=6,NameAr="بيبانثين كريم",NameEn="Bepanthen Cream",CategoryIds=[3],BrandId=5,Price=120,Color="#46a2c2",Pack="30 g"},
            new(){Id=7,NameAr="لوشن الأطفال",NameEn="Baby Care Lotion",CategoryIds=[4],BrandId=6,Price=95,Color="#c289a4",Pack="200 ml"},
            new(){Id=8,NameAr="ترمومتر رقمي",NameEn="Digital Thermometer",CategoryIds=[5],BrandId=7,Price=210,Color="#8588c7",Pack="°C"},
            new(){Id=9,NameAr="غسول لطيف",NameEn="Gentle Cleanser",CategoryIds=[3],BrandId=3,Price=280,Color="#42a697",Pack="250 ml",IsAvailable=false},
            new(){Id=10,NameAr="دواء — نموذج",NameEn="Medicine — Demo",CategoryIds=[1],Price=80,Color="#708b9b",Pack="24"}
        };
        var customerId = DevelopmentAccounts.CustomerId;
        var address = new AddressVm{CustomerId=customerId,Id=1,Label="المنزل / Home",Governorate="القاهرة / Cairo",City="مدينة نصر / Nasr City",Street="شارع مصطفى النحاس / Mostafa El Nahas St.",BuildingNumber="12",IsDefault=true,Latitude=30.0444m,Longitude=31.2357m};
        return new DemoState
        {
            Products=products, Addresses=[address], Categories=SeedCategories.ToList(),
            Brands=[new(){Id=1,Name="Panadol"},new(){Id=2,Name="Nature's care"},new(){Id=3,Name="CeraVe"},new(){Id=4,Name="Claritin"},new(){Id=5,Name="Bepanthen"},new(){Id=6,Name="Baby care"},new(){Id=7,Name="Care Plus"}],
            Orders=[new(){Id=1001,CustomerId=customerId,ShippingName="عميل تجريبي / Demo customer",ShippingPhone="01000000000",Address=address.Snapshot(),Lines=DevelopmentOrderWorkflows.Snapshot([new(products[0],2),new(products[1],1)]),DeliveryFee=30,ShippingZoneAr="مدينة نصر",ShippingZoneEn="Nasr City"}],
            Zones=[new(){Id=1,NameAr="مدينة نصر",NameEn="Nasr City",Value=30},new(){Id=2,NameAr="مصر الجديدة",NameEn="Heliopolis",Value=40}],
            Coupons=[new(){Id=1,Code="WELCOME10",Value=10}]
        };
    }
}
