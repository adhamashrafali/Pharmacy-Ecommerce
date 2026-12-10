namespace Pharmacy.BLL.Configuration;

/// <summary>Account rules shared by the services and the web layer (bound from the "Identity" configuration section).</summary>
public sealed class IdentityPolicyOptions
{
    /// <summary>When true a Customer needs a verified phone before submitting orders, prescriptions or product requests.</summary>
    public bool RequireVerifiedPhoneForOrders { get; set; } = true;
}

/// <summary>Controls what the startup seeder creates (bound from the "Seed" configuration section).</summary>
public sealed class SeedOptions
{
    /// <summary>Creates admin/pharmacist/customer/driver@demo.local with the fixed development Guids. Never enable in production.</summary>
    public bool DemoAccounts { get; set; }

    /// <summary>Password for the demo accounts. Required when <see cref="DemoAccounts"/> is true.</summary>
    public string? DemoPassword { get; set; }

    /// <summary>Optional bootstrap administrator, created once when no Admin exists. Supply through user-secrets or environment variables.</summary>
    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string AdminFirstName { get; set; } = "System";
    public string AdminLastName { get; set; } = "Administrator";
    public string AdminPhoneNumber { get; set; } = "01000000000";
}
