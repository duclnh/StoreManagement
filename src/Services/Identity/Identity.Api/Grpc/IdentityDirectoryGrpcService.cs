using Grpc.Core;
using Identity.Contract.Services.V1.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using StoreManagement.Grpc.Identity.V1;

namespace Identity.Api.Grpc
{
    public sealed class IdentityDirectoryGrpcService : IdentityDirectory.IdentityDirectoryBase
    {
        private readonly ISender _sender;

        public IdentityDirectoryGrpcService(ISender sender)
        {
            _sender = sender;
        }

        public override async Task<UserBelongsToTenantReply> UserBelongsToTenant(
            UserBelongsToTenantRequest request, ServerCallContext context)
        {
            if (!Guid.TryParse(request.UserId, out var userId) || userId == Guid.Empty
                || !Guid.TryParse(request.TenantId, out var tenantId) || tenantId == Guid.Empty)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "Valid user and tenant identifiers are required."));
            }

            var result = await _sender.Send(new UserBelongsToTenantQuery(userId, tenantId), context.CancellationToken);
            if (result.IsFailure)
            {
                throw new RpcException(new Status(StatusCode.Internal, "The user directory could not be read."));
            }

            return new UserBelongsToTenantReply { Exists = result.Value };
        }

        [Authorize]
        public override Task<ValidateSessionReply> ValidateSession(ValidateSessionRequest request, ServerCallContext context)
        {
            // JWT authentication runs Identity's existing account, session and tenant checks.
            return Task.FromResult(new ValidateSessionReply { IsValid = true });
        }
    }
}
