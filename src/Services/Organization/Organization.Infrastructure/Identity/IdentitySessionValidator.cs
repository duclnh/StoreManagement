using Grpc.Core;
using Organization.Application.Abstractions;
using StoreManagement.Grpc.Identity.V1;
using IdentityGrpc = StoreManagement.Grpc.Identity.V1.IdentityDirectory;

namespace Organization.Infrastructure.Identity
{
    public sealed class IdentitySessionValidator : IIdentitySessionValidator
    {
        private readonly IdentityGrpc.IdentityDirectoryClient _client;

        public IdentitySessionValidator(IdentityGrpc.IdentityDirectoryClient client)
        {
            _client = client;
        }

        public async Task<bool> ValidateAsync(string authorization, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(authorization))
            {
                return false;
            }

            try
            {
                var headers = new Metadata { { "authorization", authorization } };
                var reply = await _client.ValidateSessionAsync(new ValidateSessionRequest(), headers, cancellationToken: cancellationToken);
                return reply.IsValid;
            }
            catch (RpcException exception) when (exception.StatusCode is StatusCode.Unauthenticated or StatusCode.PermissionDenied)
            {
                return false;
            }
            catch (RpcException) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (RpcException exception)
            {
                throw new HttpRequestException("Identity session validation is unavailable.", exception);
            }
        }
    }
}
