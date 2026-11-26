using Helios.Modules.Employee.Infrastructure.Persistence.AgencyResources;
using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Modules.Employee.Infrastructure.Persistence.Employees;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Infrastructure.Persistence.AgencyVehicles;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Infrastructure.Persistence.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Infrastructure.Persistence.Vehicles;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Infrastructure.Persistence.Agencies;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Infrastructure.Persistence.Functions;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Employee.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Mitarbeiter.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddEmployeeInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<EmployeeDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(EmployeeDbContext).Assembly.FullName)
                .MigrationsHistoryTable(EmployeeDbContext.MigrationsHistoryTable, EmployeeDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<EmployeeDbContext>());
        services.AddScoped<IResourceFunctionRepository, ResourceFunctionRepository>();
        services.AddScoped<IAgencyRepository, AgencyRepository>();
        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<IVehicleLeaveRepository, VehicleLeaveRepository>();
        services.AddScoped<IAgencyEmployeeRepository, AgencyEmployeeRepository>();
        services.AddScoped<IAgencyVehicleRepository, AgencyVehicleRepository>();
        services.AddScoped<IAgencyVehiclePeriodRepository, AgencyVehiclePeriodRepository>();
        services.AddScoped<IStaffMemberRepository, StaffMemberRepository>();
        services.AddScoped<IStaffLeaveRepository, StaffLeaveRepository>();
        services.AddScoped<IAgencyEmployeePeriodRepository, AgencyEmployeePeriodRepository>();
        services.AddScoped<IAgencyResourceNumberAllocator, AgencyResourceNumberAllocator>();
        return services;
    }
}
