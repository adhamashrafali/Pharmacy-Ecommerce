using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Pharmacy.BLL;
using Pharmacy.BLL.Storage;
using Pharmacy.Web.Services;
using Microsoft.EntityFrameworkCore;
using Pharmacy.DAL.Data;

namespace Pharmacy.Web
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddControllersWithViews();
            if(builder.Environment.IsDevelopment()) { builder.Services.AddSingleton<DevelopmentAccounts>(); builder.Services.AddSingleton<DevelopmentUiStore>(); builder.Services.AddScoped<DevelopmentOrderWorkflows>(); }
            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
            {
                options.Cookie.Name=".PharmaCare.DevelopmentAuth";
                options.Cookie.HttpOnly=true;
                options.Cookie.SameSite=SameSiteMode.Lax;
                options.Cookie.SecurePolicy=builder.Environment.IsDevelopment()?CookieSecurePolicy.SameAsRequest:CookieSecurePolicy.Always;
                options.LoginPath="/Auth/Login"; options.AccessDeniedPath="/Auth/AccessDenied";
                options.ExpireTimeSpan=TimeSpan.FromHours(1);
                options.Events.OnValidatePrincipal=async context =>
                {
                    var accounts=context.HttpContext.RequestServices.GetService<DevelopmentAccounts>();
                    if(!builder.Environment.IsDevelopment() || accounts==null || !accounts.Valid(context.Principal!))
                    { context.RejectPrincipal(); await context.HttpContext.SignOutAsync(); }
                };
            });
            builder.Services.AddAuthorization();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddDistributedMemoryCache();
            builder.Services.AddSession(options => { options.Cookie.Name = ".PharmaCare.Demo"; options.Cookie.IsEssential = true; options.IdleTimeout = TimeSpan.FromHours(4); });
            builder.Services.AddScoped<Pharmacy.Web.Models.UiText>();
            builder.Services.AddScoped<Pharmacy.Web.Services.IPharmacyUiService, Pharmacy.Web.Services.MockPharmacy>();
            builder.Services.AddSingleton<IFileStorage, LocalFileStorage>();
            builder.Services.AddPharmacyBusinessServices();

            builder.Services.AddDbContext<PharmacyDbContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("Pharmacy")));

            var app = builder.Build();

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
