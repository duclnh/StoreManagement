using BuildingBlocks.AspNetCore.Grpc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Organization.Application.Abstractions;
using Organization.Infrastructure.Identity;
using IdentityGrpc = StoreManagement.Grpc.Identity.V1.IdentityDirectory;

namespace Organization.Infrastructure.DependencyInjections.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddOrganizationInfrastructure(this IServiceCollection services,
            IConfiguration configuration, IHostEnvironment environment)
        {
            services.AddInternalGrpcClient<IdentityGrpc.IdentityDirectoryClient>(configuration, environment, "Identity");
            services.AddScoped<IIdentityDirectory, IdentityDirectory>();
            services.AddScoped<IIdentitySessionValidator, IdentitySessionValidator>();
            return services;
        }
    }
}
