using System.Security.Cryptography;
using System.Text;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Configuration;

namespace BuildingBlocks.AspNetCore.Grpc
{
    public sealed class ServiceKeyInterceptor : Interceptor
    {
        private readonly IConfiguration _configuration;

        public ServiceKeyInterceptor(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
            TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
        {
            var expected = _configuration["ServiceAuthentication:Key"];
            var keys = context.RequestHeaders.Where(entry => entry.Key == "x-service-key").ToArray();
            var actual = keys.Length == 1 ? keys[0].Value : string.Empty;
            if (string.IsNullOrWhiteSpace(expected) || expected.Length < 32 || actual.Length > 4096
                || !CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(actual))))
            {
                throw new RpcException(new Status(StatusCode.Unauthenticated, "A valid service credential is required."));
            }

            return continuation(request, context);
        }
    }
}
