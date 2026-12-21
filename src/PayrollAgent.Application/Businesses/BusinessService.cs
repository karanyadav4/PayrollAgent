using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Application.Common;
using PayrollAgent.Domain.Entities;

namespace PayrollAgent.Application.Businesses;

public sealed class BusinessService(IAppDbContext db, ICurrentUser user, IValidator<BusinessRequest> validator)
{
    public async Task<Guid> RequireBusinessIdAsync(CancellationToken ct) =>
        await user.GetBusinessIdAsync(ct) ?? throw new BusinessNotSetUpException();

    public async Task<BusinessResponse> GetAsync(CancellationToken ct)
    {
        var id = await RequireBusinessIdAsync(ct);
        var b = await db.Businesses.AsNoTracking().SingleAsync(x => x.Id == id, ct);
        return BusinessResponse.From(b);
    }

    public async Task<BusinessResponse> CreateAsync(BusinessRequest request, CancellationToken ct)
    {
        request = Normalise(request);
        await validator.ValidateAndThrowAsync(request, ct);
        if (await user.GetBusinessIdAsync(ct) is not null) throw new ConflictException("Your business profile already exists. Use PUT /api/business to change it.");
        if (await db.Businesses.AnyAsync(ct)) throw new ConflictException("A business is already set up on this installation.");

        var b = new Business
        {
            Name = request.Name, LegalName = request.LegalName, Pan = request.Pan, AddressLine1 = request.AddressLine1,
            City = request.City, State = request.State, Pincode = request.Pincode, Email = request.Email, Phone = request.Phone,
        };
        Apply(b, request);
        db.Businesses.Add(b);
        await db.SaveChangesAsync(ct);
        await user.SetBusinessIdAsync(b.Id, ct);
        return BusinessResponse.From(b);
    }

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

    private static BusinessRequest Normalise(BusinessRequest r) => r with
    {
        Name = r.Name?.Trim() ?? "", LegalName = r.LegalName?.Trim() ?? "",
        Pan = r.Pan?.Trim().ToUpperInvariant() ?? "", Tan = Upper(r.Tan), Gstin = Upper(r.Gstin),
        State = r.State?.Trim().ToUpperInvariant() ?? "", AddressLine2 = Blank(r.AddressLine2),
        PfEstablishmentCode = Blank(r.PfEstablishmentCode), EsiEmployerCode = Blank(r.EsiEmployerCode),
        PtRegistrationNumber = Blank(r.PtRegistrationNumber),
    };

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Upper(string? s) => Blank(s)?.ToUpperInvariant();

    private static void Apply(Business b, BusinessRequest r)
    {
        b.Name = r.Name; b.LegalName = r.LegalName; b.Constitution = r.Constitution; b.Pan = r.Pan; b.Tan = r.Tan;
        b.Gstin = r.Gstin; b.AddressLine1 = r.AddressLine1; b.AddressLine2 = r.AddressLine2; b.City = r.City;
        b.State = r.State; b.Pincode = r.Pincode; b.Email = r.Email; b.Phone = r.Phone;
        b.PfEstablishmentCode = r.PfEstablishmentCode; b.EsiEmployerCode = r.EsiEmployerCode;
        b.PtRegistrationNumber = r.PtRegistrationNumber;
    }
}
