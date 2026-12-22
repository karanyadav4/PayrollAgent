using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Application.Businesses;
using PayrollAgent.Domain;

namespace PayrollAgent.Api.Tests;

public class BusinessSetupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>Only one business is allowed, so one saved without its owner could never be reached or replaced.</summary>
    [Fact]
    public async Task No_business_is_saved_when_linking_it_to_the_user_fails()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var service = new BusinessService(db, new UserThatCannotBeLinked(), scope.ServiceProvider.GetRequiredService<IValidator<BusinessRequest>>());
        var request = new BusinessRequest("Chai Point", "Chai Point Foods LLP", Constitution.Llp, "ABCDE1234F", null, null,
            "12 MG Road", null, "Pune", "MH", "411001", "hr@chai.example", "9876543210", null, null, null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync(request, default));
        Assert.False(await db.Businesses.AnyAsync());
    }

    private sealed class UserThatCannotBeLinked : ICurrentUser
    {
        public string UserId => "someone";
        public Task<Guid?> GetBusinessIdAsync(CancellationToken ct = default) => Task.FromResult<Guid?>(null);
        public Task SetBusinessIdAsync(Guid businessId, CancellationToken ct = default) => throw new InvalidOperationException();
    }
}
