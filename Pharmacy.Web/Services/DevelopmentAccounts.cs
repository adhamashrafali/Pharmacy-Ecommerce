using Microsoft.AspNetCore.Identity;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using System.Security.Claims;
using System.Security.Cryptography;

namespace Pharmacy.Web.Services;

// Registered ONLY in Development. No database writes, external messages or production fallback.
public sealed class DevelopmentAccounts
{
    public static readonly Guid CustomerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid DriverId = Guid.Parse("10000000-0000-0000-0000-000000000004");
    private readonly object gate = new();
    private readonly Dictionary<Guid, (ApplicationUser User, string Role)> users = [];
    private sealed class IssuedToken(string token, DateTime expires, DateTime sentAt)
    {
        public string Token = token;
        public DateTime Expires = expires;
        public DateTime SentAt = sentAt;
        public int FailedAttempts;
    }
    private readonly Dictionary<(Guid, string), IssuedToken> tokens = [];

    private readonly PasswordHasher<ApplicationUser> hasher = new();
    public DevelopmentAccounts(IHostEnvironment environment)
    {
        if (!environment.IsDevelopment()) throw new InvalidOperationException("Development accounts are disabled.");
        foreach(var (id,role) in new[]{(CustomerId,AppRoles.Customer),(Guid.Parse("10000000-0000-0000-0000-000000000002"),AppRoles.Admin),(Guid.Parse("10000000-0000-0000-0000-000000000003"),AppRoles.Pharmacist),(DriverId,AppRoles.Driver)})
            Add(new RegistrationVm{FirstName=role,LastName="Demo",Email=$"{role.ToLowerInvariant()}@demo.local",PhoneNumber="01000000000",Password="Demo-Pharma!2026"}, role, id);
    }
    private UserSummaryVm Project((ApplicationUser User,string Role) entry) => new(entry.User.Id,entry.User.FirstName,entry.User.LastName,entry.User.Email!,entry.User.PhoneNumber!,entry.Role,entry.User.IsActive,entry.User.PhoneNumberConfirmed);
    public IReadOnlyList<UserSummaryVm> List(string role) { lock(gate) return users.Values.Where(x=>x.Role==role).Select(Project).ToList(); }
    public UserSummaryVm? Find(Guid id) { lock(gate) return users.TryGetValue(id,out var e)?Project(e):null; }
    public Guid? FindEmail(string email) { lock(gate) return users.Values.FirstOrDefault(x=>x.User.NormalizedEmail==email.Trim().ToUpperInvariant()).User?.Id; }
    public Guid? Add(RegistrationVm model,string role,Guid? id=null)
    {
        lock(gate)
        {
            if(!new[]{AppRoles.Admin,AppRoles.Customer,AppRoles.Driver,AppRoles.Pharmacist}.Contains(role)||FindEmail(model.Email)!=null) return null;
            var user=new ApplicationUser{Id=id??Guid.NewGuid(),FirstName=model.FirstName,LastName=model.LastName,Email=model.Email.Trim(),NormalizedEmail=model.Email.Trim().ToUpperInvariant(),UserName=model.Email.Trim(),PhoneNumber=model.PhoneNumber,SecurityStamp=Guid.NewGuid().ToString()};
            user.PasswordHash=hasher.HashPassword(user,model.Password);
            users.Add(user.Id,(user,role)); // Exactly one role; no role-changing operation.
            return user.Id;
        }
    }
    public ClaimsPrincipal? Login(string email,string password)
    {
        lock(gate)
        {
            var id=FindEmail(email); if(id==null)return null;
            var (user,role)=users[id.Value];
            if(!user.IsActive||user.LockoutEnd>DateTimeOffset.UtcNow)return null;
            if(hasher.VerifyHashedPassword(user,user.PasswordHash!,password)==PasswordVerificationResult.Failed)
            { if(++user.AccessFailedCount>=5){user.LockoutEnd=DateTimeOffset.UtcNow.AddMinutes(5);user.AccessFailedCount=0;} return null; }
            user.AccessFailedCount=0;
            return new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,user.Id.ToString()),new Claim(ClaimTypes.Name,user.FirstName),new Claim(ClaimTypes.Role,role),new Claim("security_stamp",user.SecurityStamp!)},"PharmaCare.Development"));
        }
    }
    public bool Valid(ClaimsPrincipal principal)
    {
        lock(gate) return Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier),out var id)&&users.TryGetValue(id,out var e)&&e.User.IsActive&&principal.FindAll(ClaimTypes.Role).Count()==1&&principal.IsInRole(e.Role)&&principal.FindFirstValue("security_stamp")==e.User.SecurityStamp;
    }
    public bool Edit(UserEditVm model)
    {
        lock(gate)
        {
            if(!users.TryGetValue(model.Id,out var e)||FindEmail(model.Email) is Guid other&&other!=model.Id)return false;
            if(e.User.PhoneNumber!=model.PhoneNumber){e.User.PhoneNumberConfirmed=false;tokens.Remove((model.Id,"phone"));}
            e.User.FirstName=model.FirstName;e.User.LastName=model.LastName;e.User.Email=model.Email.Trim();e.User.UserName=e.User.Email;e.User.NormalizedEmail=e.User.Email.ToUpperInvariant();e.User.PhoneNumber=model.PhoneNumber;e.User.SecurityStamp=Guid.NewGuid().ToString();RevokeTokens(e.User.Id);return true;
        }
    }
    public bool SetActive(Guid id,bool active) { lock(gate){if(!users.TryGetValue(id,out var e)||e.Role==AppRoles.Admin)return false;e.User.IsActive=active;e.User.SecurityStamp=Guid.NewGuid().ToString();RevokeTokens(e.User.Id);return true;} }
    public string? Issue(Guid id,string purpose)
    {
        lock (gate)
        {
            if (!users.TryGetValue(id, out var e) || !e.User.IsActive) return null;
            var now = DateTime.UtcNow;
            if (purpose == "phone" && tokens.TryGetValue((id, purpose), out var prior) && now - prior.SentAt < TimeSpan.FromSeconds(60)) return null;
            var token = purpose == "phone" ? RandomNumberGenerator.GetInt32(100000, 1000000).ToString() : Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            tokens[(id, purpose)] = new IssuedToken(token, now.Add(purpose == "phone" ? TimeSpan.FromMinutes(5) : TimeSpan.FromMinutes(10)), now);
            return token;
        }
    }
    public bool Reset(Guid id,string token,string password)
    {
        lock(gate){if(!Consume(id,"reset",token)||!users.TryGetValue(id,out var e)||!e.User.IsActive)return false;SetPassword(e.User,password);return true;}
    }
    private bool Consume(Guid id, string purpose, string token)
    {
        if (!tokens.TryGetValue((id, purpose), out var issued) || issued.Expires <= DateTime.UtcNow) return false;
        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(issued.Token), System.Text.Encoding.UTF8.GetBytes(token))) return false;
        tokens.Remove((id, purpose)); return true;
    }
    private void RevokeTokens(Guid id){foreach(var key in tokens.Keys.Where(k=>k.Item1==id).ToList())tokens.Remove(key);}
    private void SetPassword(ApplicationUser user,string password){RevokeTokens(user.Id);user.PasswordHash=hasher.HashPassword(user,password);user.SecurityStamp=Guid.NewGuid().ToString();user.AccessFailedCount=0;user.LockoutEnd=null;}
    public bool Change(Guid id,string current,string password)
    {
        lock(gate){if(!users.TryGetValue(id,out var e)||hasher.VerifyHashedPassword(e.User,e.User.PasswordHash!,current)==PasswordVerificationResult.Failed)return false;SetPassword(e.User,password);return true;}
    }
    public bool VerifyPhone(Guid id, string code)
    {
        lock (gate)
        {
            if (!tokens.TryGetValue((id, "phone"), out var issued) || issued.Expires <= DateTime.UtcNow || issued.FailedAttempts >= 5 || !users.TryGetValue(id, out var e)) return false;
            if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(issued.Token), System.Text.Encoding.UTF8.GetBytes(code)))
            { issued.FailedAttempts++; return false; }
            tokens.Remove((id, "phone")); e.User.PhoneNumberConfirmed = true; return true;
        }
    }
}
