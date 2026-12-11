using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pharmacy.BLL;
using Pharmacy.BLL.Configuration;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Services;
using Pharmacy.BLL.Storage;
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

            builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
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

                // A POST (e.g. "add to cart") cannot be replayed with a GET after sign-in, so return to the page the user came from.
                var defaultRedirectToLogin = options.Events.OnRedirectToLogin;
                options.Events.OnRedirectToLogin = context =>
                {
                    var request = context.Request;
                    var isAjax = request.Headers["X-Requested-With"] == "XMLHttpRequest";
                    if (isAjax || HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
                        return defaultRedirectToLogin(context);

                    var target = "/";
                    if (Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out var referer)
                        && string.Equals(referer.Authority, request.Host.ToString(), StringComparison.OrdinalIgnoreCase))
                        target = referer.PathAndQuery;

                    context.Response.Redirect($"{options.LoginPath.Value}?{options.ReturnUrlParameter}={Uri.EscapeDataString(target)}");
                    return Task.CompletedTask;
                };

                // Runs on every request: a disabled account, changed role or rotated security stamp ends the session immediately.
                options.Events.OnValidatePrincipal = async context =>
                {
                    var identity = context.HttpContext.RequestServices.GetRequiredService<Pharmacy.BLL.Interfaces.IAuthenticationService>();
                    if (!await identity.ValidateSessionAsync(context.Principal!, context.HttpContext.RequestAborted))
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    }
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
            //builder.Services.AddHttpClient(nameof(ConfiguredIdentityDelivery));
            //builder.Services.AddSingleton<IIdentityDelivery, ConfiguredIdentityDelivery>();
            //builder.Services.AddHttpClient(nameof(ConfiguredIdentityDelivery));
            //if (builder.Environment.IsDevelopment())
            //{
            //    builder.Services.AddSingleton<DevelopmentIdentityDelivery>();
            //    builder.Services.AddSingleton<IIdentityDelivery>(sp => sp.GetRequiredService<DevelopmentIdentityDelivery>());
            //}
            //else builder.Services.AddSingleton<IIdentityDelivery, ConfiguredIdentityDelivery>();



            /////////
            builder.Services.AddHttpClient(nameof(ConfiguredIdentityDelivery));
            if (builder.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Features:DevelopmentDelivery"))
            {
                builder.Services.AddSingleton<DevelopmentIdentityDelivery>();
                builder.Services.AddSingleton<IIdentityDelivery>(sp => sp.GetRequiredService<DevelopmentIdentityDelivery>());
            }
            else builder.Services.AddSingleton<IIdentityDelivery, ConfiguredIdentityDelivery>();
            //////////////
            ///

            //builder.Services.AddSingleton<DevelopmentIdentityDelivery>();
            //builder.Services.AddSingleton<IIdentityDelivery>(sp => sp.GetRequiredService<DevelopmentIdentityDelivery>());


            ////////////
            //if (builder.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Features:DevelopmentDelivery"))
            //{
            //    builder.Services.AddSingleton<DevelopmentIdentityDelivery>();
            //    builder.Services.AddSingleton<IIdentityDelivery>(sp => sp.GetRequiredService<DevelopmentIdentityDelivery>());
            //}
            //else builder.Services.AddSingleton<IIdentityDelivery, ConfiguredIdentityDelivery>();
            ///////////////
            builder.Services.AddSingleton<IPrivateImageStorage, PhysicalPrivateImageStorage>();
            builder.Services.AddSingleton<IFileStorage, LocalFileStorage>();
            builder.Services.AddScoped<IDriverDirectory, DriverDirectory>();
            builder.Services.AddScoped<StorefrontNavigation>();
            builder.Services.AddPharmacyBusinessServices();
            builder.Services.AddSession(options => { options.Cookie.Name = ".PharmaCare.Session"; options.Cookie.IsEssential = true; options.IdleTimeout = TimeSpan.FromHours(4); });
            builder.Services.AddScoped<Pharmacy.Web.Models.UiText>();

            var app = builder.Build();

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var seed = scope.ServiceProvider.GetRequiredService<IOptions<SeedOptions>>().Value;
                //////////////////////
                //var allowDemo = builder.Configuration.GetValue<bool>("Seed:AllowDemoInProduction");
                //if (!app.Environment.IsDevelopment() && !allowDemo) seed.DemoAccounts = false;
                /////////////////
                //if (!app.Environment.IsDevelopment()) seed.DemoAccounts = false;
              //await IdentitySeeder.SeedAsync(scope.ServiceProvider, seed);

                ////////
                var allowDemo = builder.Configuration.GetValue<bool>("Seed:AllowDemoInProduction");
                if (!app.Environment.IsDevelopment() && !allowDemo) seed.DemoAccounts = false;
                await IdentitySeeder.SeedAsync(scope.ServiceProvider, seed);
                /////////

            }

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            //if (builder.Configuration.GetValue<bool>("Diagnostics:ShowErrors"))
            //{
            //    app.UseDeveloperExceptionPage();
            //}
            //else if (!app.Environment.IsDevelopment())
            //{
            //    app.UseExceptionHandler("/Home/Error");
            //    app.UseHsts();
            //}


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
