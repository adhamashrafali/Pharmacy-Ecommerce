using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Internal;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Services;

public sealed class AddressService(PharmacyDbContext db, UserManager<ApplicationUser> users) : IAddressService
{
    public async Task<IReadOnlyList<AddressDto>> ListAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        await RequireCustomerAsync(actor, cancellationToken);
        var rows = await Owned(actor).AsNoTracking().OrderByDescending(a => a.IsDefault)
            .ThenBy(a => a.Id).ToListAsync(cancellationToken);
        return rows.Select(IdentityMappings.ToAddressDto).ToList();
    }

    public async Task<AddressDto> GetAsync(ActorDto actor, long id, CancellationToken cancellationToken = default)
    {
        await RequireCustomerAsync(actor, cancellationToken);
        return IdentityMappings.ToAddressDto(await FindAsync(Owned(actor).AsNoTracking(), id, cancellationToken));
    }

    public Task<AddressDto> CreateAsync(ActorDto actor, AddressInputDto input, CancellationToken cancellationToken = default) =>
        SaveAsync(actor, null, input, cancellationToken);

    public Task<AddressDto> UpdateAsync(ActorDto actor, long id, AddressInputDto input, CancellationToken cancellationToken = default) =>
        SaveAsync(actor, id, input, cancellationToken);

    private async Task<AddressDto> SaveAsync(ActorDto actor, long? id, AddressInputDto input, CancellationToken ct)
    {
        await RequireCustomerAsync(actor, ct);
        if (input.Latitude is not (>= -90 and <= 90) || input.Longitude is not (>= -180 and <= 180))
            throw OrderService.Invalid("Select a valid delivery location on the map.", "Latitude");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await db.DeliveryZones.AnyAsync(z => z.Id == input.ZoneId && z.IsActive, ct))
            throw OrderService.Invalid("Select an active delivery zone.", "ZoneId");
        var address = id.HasValue ? await FindAsync(Owned(actor), id.Value, ct) : new Address { CustomerId = actor.UserId };
        address.ZoneId = input.ZoneId;
        address.Label = Text(input.Label, 80, "Label", true)!;
        address.Governorate = Text(input.Governorate, 100, "Governorate", true)!;
        address.City = Text(input.City, 100, "City", true)!;
        address.District = Text(input.District, 100, "District");
        address.Street = Text(input.Street, 200, "Street", true)!;
        address.BuildingNumber = Text(input.BuildingNumber, 30, "BuildingNumber", true)!;
        address.Floor = Text(input.Floor, 20, "Floor");
        address.Apartment = Text(input.Apartment, 30, "Apartment");
        address.Landmark = Text(input.Landmark, 200, "Landmark");
        address.Directions = Text(input.Directions, 500, "Directions");
        address.Latitude = Math.Round(input.Latitude.Value, 6);
        address.Longitude = Math.Round(input.Longitude.Value, 6);
        if (input.IsDefault)
            await Owned(actor).Where(a => a.IsDefault && a.Id != address.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(a => a.IsDefault, false), ct);
        address.IsDefault = input.IsDefault;
        if (!id.HasValue) db.Addresses.Add(address);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return IdentityMappings.ToAddressDto(address);
    }

    public async Task DeleteAsync(ActorDto actor, long id, CancellationToken cancellationToken = default)
    {
        await RequireCustomerAsync(actor, cancellationToken);
        db.Addresses.Remove(await FindAsync(Owned(actor), id, cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<Address> Owned(ActorDto actor) => db.Addresses.Where(a => a.CustomerId == actor.UserId);

    private Task<ApplicationUser> RequireCustomerAsync(ActorDto actor, CancellationToken ct) =>
        OrderService.RequireAsync(users, actor, [AppRoles.Customer], ct);

    private static async Task<Address> FindAsync(IQueryable<Address> addresses, long id, CancellationToken ct) =>
        await addresses.SingleOrDefaultAsync(a => a.Id == id, ct) ??
        throw new BusinessException(BusinessError.NotFound, "Address not found.", "العنوان غير موجود.");

    private static string? Text(string? value, int max, string field, bool required = false)
    {
        value = value?.Trim();
        if (value?.Length > max || required && string.IsNullOrEmpty(value))
            throw OrderService.Invalid("Check the address fields and their lengths.", field);
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
