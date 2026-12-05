using Grpc.Core;
using Identity.Domain.Abstractions;
using StoreManagement.Grpc.Organization.V1;

namespace Identity.Infrastructure.Organization
{
    public sealed class OrganizationScopeDirectory : IOrganizationScopeDirectory
    {
        private readonly OrganizationDirectory.OrganizationDirectoryClient _client;

        public OrganizationScopeDirectory(OrganizationDirectory.OrganizationDirectoryClient client)
        {
            _client = client;
        }

        public async Task<IReadOnlyList<TenantScopeSnapshot>> GetTenantsAsync(CancellationToken cancellationToken)
        {
            try
            {
                var reply = await _client.ListTenantsAsync(new ListTenantsRequest(), cancellationToken: cancellationToken);
                return reply.Tenants.Select(Map).ToArray();
            }
            catch (RpcException) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception exception) when (exception is RpcException or FormatException or ArgumentException or InvalidOperationException)
            {
                throw new HttpRequestException("Organization tenant directory is unavailable or invalid.", exception);
            }
        }

        public async Task<OrganizationScopeSnapshotSet?> GetAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            try
            {
                var reply = await _client.GetTenantSnapshotAsync(new GetTenantSnapshotRequest
                {
                    TenantId = tenantId.ToString()
                }, cancellationToken: cancellationToken);
                if (reply.Tenant is null)
                {
                    throw new InvalidOperationException("The tenant snapshot is missing.");
                }

                var tenant = Map(reply.Tenant);
                var organizations = reply.Organizations.Select(item => new OrganizationScopeSnapshot(
                    ParseId(item.Id), ParseId(item.TenantId), item.Name, item.Status)).ToArray();
                var branches = reply.Branches.Select(item => new BranchScopeSnapshot(
                    ParseId(item.Id), ParseId(item.OrganizationId), item.Name, item.Status)).ToArray();
                var organizationIds = organizations.Select(item => item.Id).ToHashSet();
                if (tenant.Id != tenantId || organizations.Any(item => item.TenantId != tenantId)
                    || organizationIds.Count != organizations.Length
                    || branches.Select(item => item.Id).Distinct().Count() != branches.Length
                    || branches.Any(item => !organizationIds.Contains(item.OrganizationId)))
                {
                    throw new InvalidOperationException("The scope boundary is invalid.");
                }

                return new OrganizationScopeSnapshotSet(tenant, organizations, branches);
            }
            catch (RpcException exception) when (exception.StatusCode == StatusCode.NotFound)
            {
                return null;
            }
            catch (RpcException) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception exception) when (exception is RpcException or FormatException or ArgumentException or InvalidOperationException)
            {
                throw new HttpRequestException("Organization scope directory is unavailable or invalid.", exception);
            }
        }

        private static TenantScopeSnapshot Map(TenantScope tenant)
        {
            if (tenant.CreatedAt is null)
            {
                throw new InvalidOperationException("The tenant creation timestamp is missing.");
            }

            return new TenantScopeSnapshot(ParseId(tenant.Id), tenant.Code, tenant.Name,
                tenant.Status, tenant.CreatedAt.ToDateTimeOffset());
        }

        private static Guid ParseId(string value)
        {
            if (!Guid.TryParse(value, out var id) || id == Guid.Empty)
            {
                throw new FormatException("The directory identifier is invalid.");
            }

            return id;
        }
    }
}
