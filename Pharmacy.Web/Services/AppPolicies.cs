namespace Pharmacy.Web.Services;

/// <summary>Authorization policy names registered in Program.cs. Role checks live in one place instead of string literals.</summary>
public static class AppPolicies
{
    public const string AdminArea = "AdminArea";
    public const string PharmacistArea = "PharmacistArea";
    public const string DriverArea = "DriverArea";
    public const string CustomerArea = "CustomerArea";
    /// <summary>Admin or Pharmacist: reviewing orders and product requests.</summary>
    public const string RequestReview = "RequestReview";
}
