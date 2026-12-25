using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using PayrollAgent.Application.Businesses;
using PayrollAgent.Application.Dashboard;
using PayrollAgent.Application.Employees;
using PayrollAgent.Application.Payroll;

namespace PayrollAgent.Application;

public static class DependencyInjection
{
    /// <summary>Registers the services, validators and clock of this project.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddScoped<BusinessService>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<PayRunService>();
        services.AddScoped<DashboardService>();
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
