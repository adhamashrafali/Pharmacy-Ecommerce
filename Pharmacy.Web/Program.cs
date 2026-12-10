using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pharmacy.BLL;
using Pharmacy.BLL.Configuration;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Services;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Services;

namespace Pharmacy.Web
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Real ASP.NET Core Identity is used in every environment. The in-memory development accounts (no database) are an
            // explicit opt-in for Development only: Identity:UseDevelopmentAccounts=true.
            var useDevelopmentAccounts = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Identity:UseDevelopmentAccounts");

            // Add services to the container.
            builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
            if (builder.Environment.IsDevelopment())
            {
                builder.Services.AddSingleton<DevelopmentUiStore>();
                builder.Services.AddScoped<DevelopmentOrderWorkflows>();
                if (useDevelopmentAccounts) builder.Services.AddSingleton<DevelopmentAccounts>();
            }

            builder.Services.AddDbContext<PharmacyDbContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("Pharmacy")));

            builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            }).AddEntityFrameworkStores<PharmacyDbContext>().AddDefaultTokenProviders().AddClaimsPrincipalFactory<PharmacyClaimsPrincipalFactory>();
            builder.Services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromMinutes(5));
            builder.Services.Configure<IdentityPolicyOptions>(builder.Configuration.GetSection("Identity"));
            builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection("Seed"));

            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.Cookie.Name = ".PharmaCare.Identity";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.LoginPath = "/Auth/Login";
                options.AccessDeniedPath = "/Auth/AccessDenied";
                options.ExpireTimeSpan = TimeSpan.FromHours(1);
                options.SlidingExpiration = true;
                // Runs on every request: a disabled account, changed role or rotated security stamp ends the session immediately.
                options.Events.OnValidatePrincipal = async context =>
                {
                    if (useDevelopmentAccounts) return;
                    var identity = context.HttpContext.RequestServices.GetRequiredService<Pharmacy.BLL.Interfaces.IAuthenticationService>();
                    if (!await identity.ValidateSessionAsync(context.Principal!, context.HttpContext.RequestAborted))
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    }
                };
            });

            builder.Services.AddAuthentication(options =>
            {
                var scheme = useDevelopmentAccounts ? CookieAuthenticationDefaults.AuthenticationScheme : IdentityConstants.ApplicationScheme;
                options.DefaultAuthenticateScheme = scheme;
                options.DefaultChallengeScheme = scheme;
                options.DefaultSignInScheme = scheme;
            }).AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                options.Cookie.Name = ".PharmaCare.DevelopmentAuth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.LoginPath = "/Auth/Login"; options.AccessDeniedPath = "/Auth/AccessDenied";
                options.ExpireTimeSpan = TimeSpan.FromHours(1);
                options.Events.OnValidatePrincipal = async context =>
                {
                    var accounts = context.HttpContext.RequestServices.GetService<DevelopmentAccounts>();
                    if (accounts == null || !accounts.Valid(context.Principal!))
                    { context.RejectPrincipal(); await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); }
                };
            });

            builder.Services.AddAuthorization(options =>
            {
                options.AddPolicy("Staff", policy => policy.RequireRole(AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Driver));
                options.AddPolicy("CatalogManagement", policy => policy.RequireRole(AppRoles.Admin, AppRoles.Pharmacist));
                options.AddPolicy(AppPolicies.AdminArea, policy => policy.RequireRole(AppRoles.Admin));
                options.AddPolicy(AppPolicies.PharmacistArea, policy => policy.RequireRole(AppRoles.Pharmacist));
                options.AddPolicy(AppPolicies.DriverArea, policy => policy.RequireRole(AppRoles.Driver));
                options.AddPolicy(AppPolicies.CustomerArea, policy => policy.RequireRole(AppRoles.Customer));
                options.AddPolicy(AppPolicies.RequestReview, policy => policy.RequireRole(AppRoles.Admin, AppRoles.Pharmacist));
            });

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddDistributedMemoryCache();
            builder.Services.AddMemoryCache();
            builder.Services.AddHttpClient(nameof(ConfiguredIdentityDelivery));
            if (builder.Environment.IsDevelopment())
            {
                // Nothing is sent in Development; codes and reset links go to the log and the Auth pages.
                builder.Services.AddSingleton<DevelopmentIdentityDelivery>();
                builder.Services.AddSingleton<IIdentityDelivery>(sp => sp.GetRequiredService<DevelopmentIdentityDelivery>());
            }
            else builder.Services.AddSingleton<IIdentityDelivery, ConfiguredIdentityDelivery>();
            builder.Services.AddSingleton<IPrivateImageStorage, PhysicalPrivateImageStorage>();
            builder.Services.AddScoped<IDriverDirectory, DriverDirectory>();
            builder.Services.AddPharmacyBusinessServices();
            builder.Services.AddSession(options => { options.Cookie.Name = ".PharmaCare.Demo"; options.Cookie.IsEssential = true; options.IdleTimeout = TimeSpan.FromHours(4); });
            builder.Services.AddScoped<Pharmacy.Web.Models.UiText>();
            builder.Services.AddScoped<Pharmacy.Web.Services.IPharmacyUiService, Pharmacy.Web.Services.MockPharmacy>();

            var app = builder.Build();

            // Database + Identity bootstrap. Skipped only for the database-free development accounts.
            if (!useDevelopmentAccounts)
            {
                await using var scope = app.Services.CreateAsyncScope();
                if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
                    await scope.ServiceProvider.GetRequiredService<PharmacyDbContext>().Database.MigrateAsync();

                var seed = scope.ServiceProvider.GetRequiredService<IOptions<SeedOptions>>().Value;
                if (!app.Environment.IsDevelopment()) seed.DemoAccounts = false;     // demo accounts can never exist outside Development
                await IdentitySeeder.SeedAsync(scope.ServiceProvider, seed);
            }

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            app.UseRouting();
            app.UseSession();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapStaticAssets();
            app.MapControllerRoute(name: "areas", pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();

            app.Run();
        }
    }
}




//using Microsoft.AspNetCore.Authentication;
//using Microsoft.AspNetCore.Authentication.Cookies;
//using Microsoft.AspNetCore.Identity;
//using Microsoft.EntityFrameworkCore;
//using Pharmacy.BLL;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.DAL.Data;
//using Pharmacy.DAL.Entities;
//using Pharmacy.DAL.Entities;
//using Pharmacy.Web.Services;

//namespace Pharmacy.Web
//{
//    public class Program
//    {
//        public static async Task Main(string[] args)
//        {
//            var builder = WebApplication.CreateBuilder(args);

//            // Add services to the container.
//            builder.Services.AddControllersWithViews();
//            if(builder.Environment.IsDevelopment()) { builder.Services.AddSingleton<DevelopmentAccounts>(); builder.Services.AddSingleton<DevelopmentUiStore>(); builder.Services.AddScoped<DevelopmentOrderWorkflows>(); }

//            builder.Services.AddDbContext<PharmacyDbContext>(options =>
//                options.UseSqlServer(builder.Configuration.GetConnectionString("Pharmacy")));

//            builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
//            {
//                options.User.RequireUniqueEmail = true;
//                options.Password.RequiredLength = 12;
//                options.Password.RequireDigit = true;
//                options.Password.RequireUppercase = true;
//                options.Password.RequireLowercase = true;
//                options.Password.RequireNonAlphanumeric = true;
//                options.Lockout.AllowedForNewUsers = true;
//                options.Lockout.MaxFailedAccessAttempts = 5;
//                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
//            }).AddEntityFrameworkStores<PharmacyDbContext>().AddDefaultTokenProviders();
//            builder.Services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromMinutes(5));

//            builder.Services.ConfigureApplicationCookie(options =>
//            {
//                options.Cookie.Name = ".PharmaCare.Identity";
//                options.Cookie.HttpOnly = true;
//                options.Cookie.SameSite = SameSiteMode.Lax;
//                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
//                options.LoginPath = "/Auth/Login";
//                options.AccessDeniedPath = "/Auth/AccessDenied";
//                options.ExpireTimeSpan = TimeSpan.FromHours(1);
//                options.Events.OnValidatePrincipal = async context =>
//                {
//                    if (builder.Environment.IsDevelopment()) return;
//                    var identity = context.HttpContext.RequestServices.GetRequiredService<Pharmacy.BLL.Interfaces.IAuthenticationService>();
//                    if (!await identity.ValidateSessionAsync(context.Principal!, context.HttpContext.RequestAborted))
//                    {
//                        context.RejectPrincipal();
//                        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
//                    }
//                };
//            });

//            builder.Services.AddAuthentication(options =>
//            {
//                options.DefaultAuthenticateScheme = builder.Environment.IsDevelopment() ? CookieAuthenticationDefaults.AuthenticationScheme : IdentityConstants.ApplicationScheme;
//                options.DefaultChallengeScheme = builder.Environment.IsDevelopment() ? CookieAuthenticationDefaults.AuthenticationScheme : IdentityConstants.ApplicationScheme;
//                options.DefaultSignInScheme = builder.Environment.IsDevelopment() ? CookieAuthenticationDefaults.AuthenticationScheme : IdentityConstants.ApplicationScheme;
//            }).AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
//            {
//                options.Cookie.Name = ".PharmaCare.DevelopmentAuth";
//                options.Cookie.HttpOnly = true;
//                options.Cookie.SameSite = SameSiteMode.Lax;
//                options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
//                options.LoginPath = "/Auth/Login"; options.AccessDeniedPath = "/Auth/AccessDenied";
//                options.ExpireTimeSpan = TimeSpan.FromHours(1);
//                options.Events.OnValidatePrincipal = async context =>
//                {
//                    var accounts = context.HttpContext.RequestServices.GetService<DevelopmentAccounts>();
//                    if (!builder.Environment.IsDevelopment() || accounts == null || !accounts.Valid(context.Principal!))
//                    { context.RejectPrincipal(); await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); }
//                };
//            });

//            builder.Services.AddAuthorization(options =>
//            {
//                options.AddPolicy("Staff", policy => policy.RequireRole(AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Driver));
//                options.AddPolicy("CatalogManagement", policy => policy.RequireRole(AppRoles.Admin, AppRoles.Pharmacist));
//            });

//            builder.Services.AddHttpContextAccessor();
//            builder.Services.AddDistributedMemoryCache();
//            builder.Services.AddMemoryCache();
//            builder.Services.AddHttpClient(nameof(ConfiguredIdentityDelivery));
//            builder.Services.AddSingleton<IIdentityDelivery, ConfiguredIdentityDelivery>();
//            builder.Services.AddSingleton<IPrivateImageStorage, PhysicalPrivateImageStorage>();
//            builder.Services.AddPharmacyBusinessServices();
//            builder.Services.AddSession(options => { options.Cookie.Name = ".PharmaCare.Demo"; options.Cookie.IsEssential = true; options.IdleTimeout = TimeSpan.FromHours(4); });
//            builder.Services.AddScoped<Pharmacy.Web.Models.UiText>();
//            builder.Services.AddScoped<Pharmacy.Web.Services.IPharmacyUiService, Pharmacy.Web.Services.MockPharmacy>();

//            var app = builder.Build();

//            if (!app.Environment.IsDevelopment())
//            {
//                await using var scope = app.Services.CreateAsyncScope();
//                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
//                foreach (var role in new[] { AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Driver, AppRoles.Customer })
//                    if (!await roleManager.RoleExistsAsync(role))
//                    {
//                        var result = await roleManager.CreateAsync(new IdentityRole<Guid>(role));
//                        if (!result.Succeeded) throw new InvalidOperationException($"Could not initialize role {role}.");
//                    }
//            }

//            // Configure the HTTP request pipeline.
//            if (!app.Environment.IsDevelopment())
//            {
//                app.UseExceptionHandler("/Home/Error");
//                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
//                app.UseHsts();
//            }

//            app.UseHttpsRedirection();
//            app.UseRouting();
//            app.UseSession();

//            app.UseAuthentication();
//            app.UseAuthorization();

//            app.MapStaticAssets();
//            app.MapControllerRoute(name: "areas", pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
//            app.MapControllerRoute(
//                name: "default",
//                pattern: "{controller=Home}/{action=Index}/{id?}")
//                .WithStaticAssets();

//            app.Run();
//        }
//    }
//}
