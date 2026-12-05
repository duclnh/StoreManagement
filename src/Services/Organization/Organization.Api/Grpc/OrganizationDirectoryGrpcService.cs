using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MediatR;
using StoreManagement.Grpc.Organization.V1;
using Organization.Contract.Services.V1.Directory;

namespace Organization.Api.Grpc
{
    public sealed class OrganizationDirectoryGrpcService : OrganizationDirectory.OrganizationDirectoryBase
    {
        private readonly ISender _sender;

        public OrganizationDirectoryGrpcService(ISender sender)
        {
            _sender = sender;
        }

        public override async Task<ListTenantsReply> ListTenants(ListTenantsRequest request, ServerCallContext context)
        {
            var result = await _sender.Send(new Query.ListDirectoryTenants(), context.CancellationToken);
            if (result.IsFailure || result.Value is null)
            {
                throw new RpcException(new Status(StatusCode.Internal, "The tenant directory could not be read."));
            }

            var reply = new ListTenantsReply();
            reply.Tenants.AddRange(result.Value.Select(Map));
            return reply;
        }

        public override async Task<TenantSnapshotReply> GetTenantSnapshot(GetTenantSnapshotRequest request, ServerCallContext context)
        {
            if (!Guid.TryParse(request.TenantId, out var tenantId) || tenantId == Guid.Empty)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "A valid tenant identifier is required."));
            }

            var result = await _sender.Send(new Query.GetTenantSnapshot(tenantId), context.CancellationToken);
            if (result.IsFailure)
            {
                var status = result.Error.Code == "Organization.NotFound" ? StatusCode.NotFound : StatusCode.Internal;
                throw new RpcException(new Status(status, "The tenant snapshot is unavailable."));
            }

            var snapshot = result.Value ?? throw new RpcException(new Status(StatusCode.Internal, "The tenant snapshot is empty."));
            var reply = new TenantSnapshotReply { Tenant = Map(snapshot.Tenant) };
            reply.Organizations.AddRange(snapshot.Organizations.Select(item => new OrganizationScope
            {
                Id = item.Id.ToString(), TenantId = item.TenantId.ToString(), Name = item.Name, Status = item.Status
            }));
            reply.Branches.AddRange(snapshot.Branches.Select(item => new BranchScope
            {
                Id = item.Id.ToString(), OrganizationId = item.OrganizationId.ToString(), Name = item.Name, Status = item.Status
            }));
            return reply;
        }

        private static TenantScope Map(Response.TenantScope tenant)
        {
            return new TenantScope
            {
                Id = tenant.Id.ToString(), Code = tenant.Code, Name = tenant.Name,
                Status = tenant.Status, CreatedAt = Timestamp.FromDateTimeOffset(tenant.CreatedAt)
            };
        }
    }
}
