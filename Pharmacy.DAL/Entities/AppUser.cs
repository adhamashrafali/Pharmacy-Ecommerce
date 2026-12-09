using Microsoft.AspNetCore.Identity;

namespace Pharmacy.DAL.Entities;

public class ApplicationUser : IdentityUser<Guid>
{
    public string FirstName { get; set; } = null!;

    public string LastName { get; set; } = null!;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;

    // Customer Relations

    public virtual Cart? Cart { get; set; }

    public virtual ICollection<Address> Addresses { get; set; }
        = new List<Address>();

    public virtual ICollection<Order> CustomerOrders { get; set; }
        = new List<Order>();

    public virtual ICollection<WishlistItem> WishlistItems { get; set; }
        = new List<WishlistItem>();

    // Driver Relations

    public virtual ICollection<Order> DriverOrders { get; set; }
        = new List<Order>();

    // Pharmacist Relations

    public virtual ICollection<ProductRequest> ReviewedRequests { get; set; }
        = new List<ProductRequest>();
    public virtual ICollection<ProductRequest> ProductRequests { get; set; }
       = new List<ProductRequest>();
    public virtual ICollection<Order> ReviewedOrders { get; set; }
    = new List<Order>();
}