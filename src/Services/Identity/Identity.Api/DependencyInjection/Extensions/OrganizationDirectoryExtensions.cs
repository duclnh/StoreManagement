using BuildingBlocks.AspNetCore.Grpc;
using Identity.Domain.Abstractions;
using Identity.Infrastructure.Organization;
using Identity.Persistence.Repositories;
using StoreManagement.Grpc.Organization.V1;

namespace Identity.Api.DependencyInjection.Extensions
{
    public static class OrganizationDirectoryExtensions
    {
        public static IServiceCollection AddOrganizationDirectory(this IServiceCollection services,
            IConfiguration configuration, IHostEnvironment environment)
        {
            services.AddInternalGrpcClient<OrganizationDirectory.OrganizationDirectoryClient>(configuration, environment, "Organization");
            services.AddScoped<IOrganizationScopeDirectory, OrganizationScopeDirectory>();
            services.AddScoped<IOrganizationScopeProjection, OrganizationScopeProjection>();
            return services;
        }
    }
}
