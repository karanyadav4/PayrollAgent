using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Application.Common;
using PayrollAgent.Domain.Entities;

namespace PayrollAgent.Application.Businesses;

public sealed class BusinessService(IAppDbContext db, ICurrentUser user, IValidator<BusinessRequest> validator)
{
    /// <summary>The signed-in user's business. Throws if the profile is not set up yet.</summary>
    public async Task<Guid> RequireBusinessIdAsync(CancellationToken ct) =>
        await user.GetBusinessIdAsync(ct) ?? throw new BusinessNotSetUpException();

    /// <summary>The business profile.</summary>
    public async Task<BusinessResponse> GetAsync(CancellationToken ct)
    {
        var id = await RequireBusinessIdAsync(ct);
        var b = await db.Businesses.AsNoTracking().SingleAsync(x => x.Id == id, ct);
        return BusinessResponse.From(b);
    }

    /// <summary>Sets up the only business on this installation and links it to the signed-in user.</summary>
    public async Task<BusinessResponse> CreateAsync(BusinessRequest request, CancellationToken ct)
    {
        request = Normalise(request);
        await validator.ValidateAndThrowAsync(request, ct);
        if (await user.GetBusinessIdAsync(ct) is not null) throw new ConflictException("Your business profile already exists. Use PUT /api/v1/business to change it.");
        if (await db.Businesses.AnyAsync(ct)) throw new ConflictException("A business is already set up on this installation.");

        var b = new Business
        {
            Name = request.Name, LegalName = request.LegalName, Pan = request.Pan, AddressLine1 = request.AddressLine1,
            City = request.City, State = request.State, Pincode = request.Pincode, Email = request.Email, Phone = request.Phone,
        };
        Apply(b, request);
        db.Businesses.Add(b);
        await user.SetBusinessIdAsync(b.Id, ct);
        await db.SaveChangesAsync(ct); // saves the business and the user's link to it together
        return BusinessResponse.From(b);
    }

    /// <summary>Replaces every field of the business profile.</summary>
    public async Task<BusinessResponse> UpdateAsync(BusinessRequest request, CancellationToken ct)
    {
        request = Normalise(request);
        await validator.ValidateAndThrowAsync(request, ct);
        var id = await RequireBusinessIdAsync(ct);
        var b = await db.Businesses.SingleAsync(x => x.Id == id, ct);
        Apply(b, request);
        b.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return BusinessResponse.From(b);
    }

    /// <summary>Trims text and upper-cases codes, so that stray spaces and lower case pass validation.</summary>
    private static BusinessRequest Normalise(BusinessRequest r) => r with
    {
        Name = r.Name?.Trim() ?? "", LegalName = r.LegalName?.Trim() ?? "",
        Pan = r.Pan.ToCode() ?? "", Tan = r.Tan.ToCode(), Gstin = r.Gstin.ToCode(),
        State = r.State.ToCode() ?? "", AddressLine2 = r.AddressLine2.TrimToNull(),
        PfEstablishmentCode = r.PfEstablishmentCode.TrimToNull(), EsiEmployerCode = r.EsiEmployerCode.TrimToNull(),
        PtRegistrationNumber = r.PtRegistrationNumber.TrimToNull(),
    };

    /// <summary>Copies the request onto the entity.</summary>
    private static void Apply(Business b, BusinessRequest r)
    {
        b.Name = r.Name; b.LegalName = r.LegalName; b.Constitution = r.Constitution; b.Pan = r.Pan; b.Tan = r.Tan;
        b.Gstin = r.Gstin; b.AddressLine1 = r.AddressLine1; b.AddressLine2 = r.AddressLine2; b.City = r.City;
        b.State = r.State; b.Pincode = r.Pincode; b.Email = r.Email; b.Phone = r.Phone;
        b.PfEstablishmentCode = r.PfEstablishmentCode; b.EsiEmployerCode = r.EsiEmployerCode;
        b.PtRegistrationNumber = r.PtRegistrationNumber;
    }
}
