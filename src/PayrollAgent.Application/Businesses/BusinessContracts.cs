using FluentValidation;
using PayrollAgent.Application.Common;
using PayrollAgent.Domain;
using PayrollAgent.Domain.Entities;

namespace PayrollAgent.Application.Businesses;

public sealed record BusinessRequest(
    string Name,
    string LegalName,
    Constitution Constitution,
    string Pan,
    string? Tan,
    string? Gstin,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string State,
    string Pincode,
    string Email,
    string Phone,
    string? PfEstablishmentCode,
    string? EsiEmployerCode,
    string? PtRegistrationNumber);

public sealed record BusinessResponse(
    Guid Id, string Name, string LegalName, Constitution Constitution, string Pan, string? Tan, string? Gstin,
    string AddressLine1, string? AddressLine2, string City, string State, string Pincode, string Email, string Phone,
    string? PfEstablishmentCode, string? EsiEmployerCode, string? PtRegistrationNumber)
{
    /// <summary>Copies a business into the shape the API returns.</summary>
    public static BusinessResponse From(Business b) => new(
        b.Id, b.Name, b.LegalName, b.Constitution, b.Pan, b.Tan, b.Gstin, b.AddressLine1, b.AddressLine2, b.City,
        b.State, b.Pincode, b.Email, b.Phone, b.PfEstablishmentCode, b.EsiEmployerCode, b.PtRegistrationNumber);
}

public sealed class BusinessRequestValidator : AbstractValidator<BusinessRequest>
{
    /// <summary>Sets the rules for each field.</summary>
    public BusinessRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.LegalName).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Constitution).IsInEnum();
        RuleFor(x => x.Pan).NotEmpty().Pan();
        RuleFor(x => x.Tan).Matches("^[A-Z]{4}[0-9]{5}[A-Z]$").WithMessage("TAN looks wrong (e.g. MUMA12345B).");
        RuleFor(x => x.Gstin).Matches("^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$").WithMessage("GSTIN looks wrong.");
        RuleFor(x => x.AddressLine1).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AddressLine2).MaximumLength(200);
        RuleFor(x => x.City).NotEmpty().MaximumLength(80);
        RuleFor(x => x.State).IndianState();
        RuleFor(x => x.Pincode).NotEmpty().Pincode();
        RuleFor(x => x.Email).NotEmpty().Email();
        RuleFor(x => x.Phone).NotEmpty().Mobile();
        RuleFor(x => x.PfEstablishmentCode).MaximumLength(30);
        RuleFor(x => x.EsiEmployerCode).MaximumLength(30);
        RuleFor(x => x.PtRegistrationNumber).MaximumLength(40);
    }
}
