using Grpc.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BuildingBlocks.AspNetCore.Grpc
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddInternalGrpcServer(this IServiceCollection services)
        {
            services.AddGrpc(options => options.Interceptors.Add<ServiceKeyInterceptor>());
            return services;
        }

        public static IServiceCollection AddInternalGrpcClient<TClient>(this IServiceCollection services,
            IConfiguration configuration, IHostEnvironment environment, string serviceName)
            where TClient : ClientBase<TClient>
        {
            var setting = $"Services:{serviceName}:GrpcUrl";
            if (!Uri.TryCreate(configuration[setting], UriKind.Absolute, out var address)
                || (address.Scheme != "https" && address.Scheme != "http")
                || address.AbsolutePath != "/" || !string.IsNullOrEmpty(address.Query)
                || !string.IsNullOrEmpty(address.Fragment) || !string.IsNullOrEmpty(address.UserInfo))
            {
                throw new InvalidOperationException($"{setting} must be an absolute HTTP(S) origin.");
            }

            if (address.Scheme != "https" && !address.IsLoopback && !environment.IsDevelopment())
            {
                throw new InvalidOperationException($"{setting} requires HTTPS outside loopback and Development.");
            }

            var key = configuration["ServiceAuthentication:Key"];
            if (string.IsNullOrWhiteSpace(key) || key.Length < 32 || key.Length > 4096
                || key.Any(character => character < 32 || character > 126))
            {
                throw new InvalidOperationException("ServiceAuthentication:Key must contain 32 to 4096 printable ASCII characters.");
            }

            services.AddGrpcClient<TClient>(options => options.Address = address)
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
                .AddInterceptor(() => new ServiceClientInterceptor(key));
            return services;
        }
    }
}
