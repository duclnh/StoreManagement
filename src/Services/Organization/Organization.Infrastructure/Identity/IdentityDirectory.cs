using Grpc.Core;
using Organization.Application.Abstractions;
using StoreManagement.Grpc.Identity.V1;
using IdentityGrpc = StoreManagement.Grpc.Identity.V1.IdentityDirectory;

namespace Organization.Infrastructure.Identity
{
    public sealed class IdentityDirectory : IIdentityDirectory
    {
        private readonly IdentityGrpc.IdentityDirectoryClient _client;

        public IdentityDirectory(IdentityGrpc.IdentityDirectoryClient client)
        {
            _client = client;
        }

        public async Task<bool> UserExistsAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken)
        {
            try
            {
                var reply = await _client.UserBelongsToTenantAsync(new UserBelongsToTenantRequest
                {
                    UserId = userId.ToString(), TenantId = tenantId.ToString()
                }, cancellationToken: cancellationToken);
                return reply.Exists;
            }
            catch (RpcException) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (RpcException exception)
            {
                throw new HttpRequestException("Identity user directory is unavailable.", exception);
            }
        }
    }
}
