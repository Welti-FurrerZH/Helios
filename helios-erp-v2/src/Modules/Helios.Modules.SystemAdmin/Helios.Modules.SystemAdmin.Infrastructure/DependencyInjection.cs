using Helios.Modules.SystemAdmin.Infrastructure.Persistence.ApprovalLimits;
using Helios.Modules.SystemAdmin.Application.ApprovalLimits;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence.Companies;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence.Departments;
using Helios.Modules.SystemAdmin.Application.Notices;
using Helios.Modules.SystemAdmin.Application.Replacements;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence.Notices;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence.Replacements;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence.Types;
using Helios.Modules.SystemAdmin.Application.Access;
using Helios.Modules.SystemAdmin.Application.Memberships;
using Helios.Modules.SystemAdmin.Application.Roles;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence.Devices;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Helios.Shared.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.SystemAdmin.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext, Datenzugriff und Passwort-Hash des Moduls Systemverwaltung.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddSystemAdminInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<SystemAdminDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(SystemAdminDbContext).Assembly.FullName)
                .MigrationsHistoryTable(SystemAdminDbContext.MigrationsHistoryTable, SystemAdminDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<SystemAdminDbContext>());
        services.AddScoped<IIdentityStore, IdentityStore>();
        services.AddScoped<ISignInDeviceStore, SignInDeviceStore>();
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<ITypeGroupRepository, TypeGroupRepository>();
        services.AddScoped<INoticeRepository, NoticeRepository>();
        services.AddScoped<IReplacementRepository, ReplacementRepository>();
        services.AddScoped<IUserAdminRepository, UserAdminRepository>();
        services.AddScoped<IRoleAdminRepository, RoleAdminRepository>();
        services.AddScoped<IMembershipAdminRepository, MembershipAdminRepository>();
        services.AddScoped<IAccessAdminRepository, AccessAdminRepository>();

        services.AddScoped<IApprovalLimitRepository, ApprovalLimitRepository>();

        // Der Host kann vorher einen eigenen Hasher registrieren (z. B. Tests mit weniger Iterationen).
        services.TryAddSingleton<IPasswordHasher>(new Pbkdf2PasswordHasher());
        return services;
    }
}
