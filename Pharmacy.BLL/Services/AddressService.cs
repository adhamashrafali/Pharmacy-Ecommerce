using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Internal;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Pharmacy.BLL.Services;

public sealed class AddressService : IAddressService
{
    private readonly PharmacyDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    public AddressService(PharmacyDbContext db, UserManager<ApplicationUser> users)
    {
        _db = db;
        _users = users;
    }

    public async Task<IReadOnlyList<AddressDto>> ListAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        var user = await RequireCustomerAsync(actor, cancellationToken);
        var addresses = await _db.Addresses.AsNoTracking().Include(a => a.Zone)
            .Where(a => a.CustomerId == user.Id)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);
        return addresses.Select(IdentityMappings.ToAddressDto).ToList();
    }

    public async Task<AddressDto> GetAsync(ActorDto actor, long id, CancellationToken cancellationToken = default)
    {
        var user = await RequireCustomerAsync(actor, cancellationToken);
        if (id <= 0) throw Invalid("The address ID is invalid.", "Id");
        var address = await _db.Addresses.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == id && a.CustomerId == user.Id, cancellationToken);
        return address is null ? throw NotFound() : IdentityMappings.ToAddressDto(address);
    }

    public async Task<AddressDto> CreateAsync(ActorDto actor, AddressInputDto input, CancellationToken cancellationToken = default)
    {
        var user = await RequireCustomerAsync(actor, cancellationToken);
        ValidateInput(input);
        await RequireActiveZoneAsync(input.ZoneId, cancellationToken);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        if (input.IsDefault) await ClearDefaultAsync(user.Id, null, cancellationToken);
        var address = new Address { CustomerId = user.Id };
        ApplyInput(address, input);
        _db.Addresses.Add(address);
        await SaveAddressAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return IdentityMappings.ToAddressDto(address);
    }

    public async Task<AddressDto> UpdateAsync(ActorDto actor, long id, AddressInputDto input, CancellationToken cancellationToken = default)
    {
        var user = await RequireCustomerAsync(actor, cancellationToken);
        if (id <= 0) throw Invalid("The address ID is invalid.", "Id");
        ValidateInput(input);
        await RequireActiveZoneAsync(input.ZoneId, cancellationToken);
        var address = await _db.Addresses.SingleOrDefaultAsync(a => a.Id == id && a.CustomerId == user.Id, cancellationToken);
        if (address is null) throw NotFound();
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        if (input.IsDefault) await ClearDefaultAsync(user.Id, address.Id, cancellationToken);
        ApplyInput(address, input);
        await SaveAddressAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return IdentityMappings.ToAddressDto(address);
    }

    public async Task DeleteAsync(ActorDto actor, long id, CancellationToken cancellationToken = default)
    {
        var user = await RequireCustomerAsync(actor, cancellationToken);
        if (id <= 0) throw Invalid("The address ID is invalid.", "Id");
        var address = await _db.Addresses.SingleOrDefaultAsync(a => a.Id == id && a.CustomerId == user.Id, cancellationToken);
        if (address is null) throw NotFound();
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        _db.Addresses.Remove(address);
        await SaveAddressAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<ApplicationUser> RequireCustomerAsync(ActorDto actor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (actor is null || actor.UserId == Guid.Empty || actor.Role != AppRoles.Customer) throw Forbidden();
        var user = await _users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || !user.IsActive) throw Forbidden();
        var roles = await _users.GetRolesAsync(user);
        if (roles.Count != 1 || roles[0] != AppRoles.Customer) throw Forbidden();
        return user;
    }

    private async Task RequireActiveZoneAsync(int zoneId, CancellationToken cancellationToken)
    {
        if (zoneId <= 0 || !await _db.DeliveryZones.AnyAsync(z => z.Id == zoneId && z.IsActive, cancellationToken))
            throw Invalid("Select an active delivery zone.", "ZoneId");
    }

    private async Task ClearDefaultAsync(Guid customerId, long? exceptId, CancellationToken cancellationToken)
    {
        var defaults = await _db.Addresses.Where(a => a.CustomerId == customerId && a.IsDefault && (!exceptId.HasValue || a.Id != exceptId.Value))
            .ToListAsync(cancellationToken);
        foreach (var address in defaults) address.IsDefault = false;
    }

    private async Task SaveAddressAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new BusinessException(BusinessError.RuleViolation, "The address could not be saved because it conflicts with an existing address or is in use.",
                "تعذر حفظ العنوان بسبب تعارض مع عنوان موجود أو لارتباطه ببيانات أخرى.");
        }
    }

    private static void ValidateInput(AddressInputDto input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Fits(input.Label, 80) || !Fits(input.Governorate, 100) || !Fits(input.City, 100) ||
            !Fits(input.District, 100) || !Fits(input.Street, 200) || !Fits(input.BuildingNumber, 30) ||
            !Fits(input.Floor, 20) || !Fits(input.Apartment, 30) || !Fits(input.Landmark, 200) ||
            !Fits(input.Directions, 500)) throw Invalid("One or more address fields exceed the allowed length.");
        if (string.IsNullOrWhiteSpace(input.Label) || string.IsNullOrWhiteSpace(input.Governorate) ||
            string.IsNullOrWhiteSpace(input.City) || string.IsNullOrWhiteSpace(input.Street) ||
            string.IsNullOrWhiteSpace(input.BuildingNumber)) throw Invalid("Complete all required address fields.");
        if (!input.Latitude.HasValue || !input.Longitude.HasValue || input.Latitude is < -90 or > 90 || input.Longitude is < -180 or > 180)
            throw Invalid("Enter valid latitude and longitude coordinates.", "Latitude");
    }

    private static bool Fits(string? value, int maxLength) => value is null || value.Trim().Length <= maxLength;

    private static void ApplyInput(Address address, AddressInputDto input)
    {
        address.Label = input.Label.Trim();
        address.ZoneId = input.ZoneId;
        address.Governorate = input.Governorate.Trim();
        address.City = input.City.Trim();
        address.District = Clean(input.District);
        address.Street = input.Street.Trim();
        address.BuildingNumber = input.BuildingNumber.Trim();
        address.Floor = Clean(input.Floor);
        address.Apartment = Clean(input.Apartment);
        address.Landmark = Clean(input.Landmark);
        address.Directions = Clean(input.Directions);
        address.Latitude = decimal.Round(input.Latitude!.Value, 6, MidpointRounding.AwayFromZero);
        address.Longitude = decimal.Round(input.Longitude!.Value, 6, MidpointRounding.AwayFromZero);
        address.IsDefault = input.IsDefault;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static BusinessException Invalid(string message, string? field = null) =>
        new(BusinessError.Validation, message, "تحقق من بيانات العنوان.", field);

    private static BusinessException Forbidden() =>
        new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");

    private static BusinessException NotFound() =>
        new(BusinessError.NotFound, "The address was not found.", "العنوان غير موجود.");
}
