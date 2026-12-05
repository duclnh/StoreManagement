using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BuildingBlocks.AspNetCore.Grpc;
using Grpc.Core;
using Grpc.Net.Client;
using Identity.Api.DependencyInjection.Extensions;
using Identity.Api.Grpc;
using Identity.Application.UserCases.V1.Queries.Identity;
using Identity.Domain.Abstractions;
using Identity.Domain.Entities.Identity;
using Identity.Infrastructure.Organization;
using Identity.Persistence;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Moq;
using StoreManagement.Grpc.Identity.V1;
using StoreManagement.Grpc.Organization.V1;
using Xunit;

namespace Identity.Test.Integration
{
    public sealed class GrpcCommunicationTests
    {
        private const string Secret = "grpc-tests-service-and-signing-key-at-least-32-characters";

        [Fact]
        public async Task IdentityDirectoryChecksCredentialTenantAndRevocationOverGrpc()
        {
            var database = Guid.NewGuid().ToString();
            var projection = new Mock<IOrganizationScopeProjection>();
            projection.Setup(item => item.RefreshAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            using var server = new TestServer(new WebHostBuilder()
                .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ServiceAuthentication:Key"] = Secret,
                    ["JwtOptions:SecretKey"] = Secret,
                    ["JwtOptions:Issuer"] = "grpc-tests",
                    ["JwtOptions:Audience"] = "grpc-tests"
                }))
                .ConfigureServices((context, services) =>
                {
                    services.AddRouting();
                    services.AddInternalGrpcServer();
                    services.AddGrpc(options => options.EnableDetailedErrors = true);
                    services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(database));
                    services.AddIdentityCore<AppUser>().AddRoles<AppRole>().AddEntityFrameworkStores<ApplicationDbContext>();
                    services.AddJwtAuthenticationApplication(context.Configuration);
                    services.AddSingleton(projection.Object);
                    services.AddSingleton(Mock.Of<Identity.Domain.Repositories.IRolePermissionRepository>());
                    services.AddSingleton(Mock.Of<IIdentityTenantContext>());
                    services.AddMediatR(config => config.RegisterServicesFromAssembly(typeof(UserBelongsToTenantQueryHandler).Assembly));
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints => endpoints.MapGrpcService<IdentityDirectoryGrpcService>());
                }));
            var userId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            var sessionId = Guid.NewGuid();
            using (var scope = server.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                db.Users.Add(new AppUser
                {
                    Id = userId, TenantId = tenantId, UserName = "grpc-user", NormalizedUserName = "GRPC-USER",
                    FirstName = "Test", LastName = "User", FullName = "Test User"
                });
                db.LoginSessions.Add(new LoginSession(sessionId, userId, "hash", null, null,
                    DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1)));
                await db.SaveChangesAsync();
            }

            using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpClient = server.CreateClient() });
            var client = new IdentityDirectory.IdentityDirectoryClient(channel);
            var request = new UserBelongsToTenantRequest { UserId = userId.ToString(), TenantId = tenantId.ToString() };
            var denied = await Assert.ThrowsAsync<RpcException>(() => client.UserBelongsToTenantAsync(request).ResponseAsync);
            Assert.True(denied.StatusCode == StatusCode.Unauthenticated, denied.ToString());
            var headers = new Metadata { { "x-service-key", Secret } };
            Assert.True((await client.UserBelongsToTenantAsync(request, headers)).Exists);
            request.TenantId = Guid.NewGuid().ToString();
            Assert.False((await client.UserBelongsToTenantAsync(request, headers)).Exists);
            request.UserId = "invalid";
            var invalid = await Assert.ThrowsAsync<RpcException>(() => client.UserBelongsToTenantAsync(request, headers).ResponseAsync);
            Assert.Equal(StatusCode.InvalidArgument, invalid.StatusCode);
            var noBearer = await Assert.ThrowsAsync<RpcException>(() => client.ValidateSessionAsync(new ValidateSessionRequest(), headers).ResponseAsync);
            Assert.Equal(StatusCode.Unauthenticated, noBearer.StatusCode);

            var token = new JwtSecurityToken("grpc-tests", "grpc-tests", new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(ClaimTypes.Sid, sessionId.ToString()),
                new Claim("tenant_id", tenantId.ToString())
            }, expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret)), SecurityAlgorithms.HmacSha256));
            headers.Add("authorization", "Bearer " + new JwtSecurityTokenHandler().WriteToken(token));
            Assert.True((await client.ValidateSessionAsync(new ValidateSessionRequest(), headers)).IsValid);
            using (var scope = server.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                (await db.LoginSessions.SingleAsync(item => item.Id == sessionId)).Revoke(DateTimeOffset.UtcNow);
                await db.SaveChangesAsync();
            }

            var revoked = await Assert.ThrowsAsync<RpcException>(() => client.ValidateSessionAsync(new ValidateSessionRequest(), headers).ResponseAsync);
            Assert.Equal(StatusCode.Unauthenticated, revoked.StatusCode);
            projection.Verify(item => item.RefreshAsync(tenantId, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task OrganizationAdapterPreservesNotFoundOutagesAndScopeBoundary()
        {
            var tenantId = Guid.NewGuid();
            var fake = new FakeOrganizationDirectory(tenantId);
            using var server = new TestServer(new WebHostBuilder()
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddGrpc();
                    services.AddSingleton(fake);
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    app.UseEndpoints(endpoints => endpoints.MapGrpcService<FakeOrganizationDirectory>());
                }));
            using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpClient = server.CreateClient() });
            var adapter = new OrganizationScopeDirectory(new OrganizationDirectory.OrganizationDirectoryClient(channel));
            var snapshot = await adapter.GetAsync(tenantId, default);
            Assert.NotNull(snapshot);
            Assert.Equal(tenantId, snapshot.Tenant.Id);
            fake.Mode = "missing";
            Assert.Null(await adapter.GetAsync(tenantId, default));
            fake.Mode = "unavailable";
            await Assert.ThrowsAsync<HttpRequestException>(() => adapter.GetAsync(tenantId, default));
            fake.Mode = "cross-tenant";
            await Assert.ThrowsAsync<HttpRequestException>(() => adapter.GetAsync(tenantId, default));
            fake.Mode = "malformed";
            await Assert.ThrowsAsync<HttpRequestException>(() => adapter.GetAsync(tenantId, default));
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adapter.GetAsync(tenantId, cancellation.Token));
        }

        [Theory]
        [InlineData("http://organization-api:8081", "Production", false)]
        [InlineData("http://organization-api:8081", "Development", true)]
        [InlineData("http://localhost:5103", "Production", true)]
        [InlineData("https://organization-api:8081", "Production", true)]
        [InlineData("https://organization-api:8081/path", "Production", false)]
        public void GrpcClientRegistrationEnforcesTransportConfiguration(string address, string environmentName, bool allowed)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ServiceAuthentication:Key"] = Secret,
                ["Services:Organization:GrpcUrl"] = address
            }).Build();
            var environment = Mock.Of<IHostEnvironment>(item => item.EnvironmentName == environmentName);
            var services = new ServiceCollection();
            if (allowed)
            {
                services.AddInternalGrpcClient<OrganizationDirectory.OrganizationDirectoryClient>(config, environment, "Organization");
            }
            else
            {
                Assert.Throws<InvalidOperationException>(() =>
                    services.AddInternalGrpcClient<OrganizationDirectory.OrganizationDirectoryClient>(config, environment, "Organization"));
            }
        }

        public sealed class FakeOrganizationDirectory : OrganizationDirectory.OrganizationDirectoryBase
        {
            private readonly Guid _tenantId;
            public string Mode { get; set; } = "valid";

            public FakeOrganizationDirectory(Guid tenantId)
            {
                _tenantId = tenantId;
            }

            public override Task<TenantSnapshotReply> GetTenantSnapshot(GetTenantSnapshotRequest request, ServerCallContext context)
            {
                if (Mode == "missing" || Mode == "unavailable")
                {
                    throw new RpcException(new Status(Mode == "missing" ? StatusCode.NotFound : StatusCode.Unavailable, "Test failure"));
                }

                var reply = new TenantSnapshotReply
                {
                    Tenant = new TenantScope
                    {
                        Id = Mode == "malformed" ? "invalid" : _tenantId.ToString(), Code = "TEST", Name = "Tenant",
                        Status = true, CreatedAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow)
                    }
                };
                if (Mode == "cross-tenant")
                {
                    reply.Organizations.Add(new OrganizationScope
                    {
                        Id = Guid.NewGuid().ToString(), TenantId = Guid.NewGuid().ToString(), Name = "Other tenant"
                    });
                }

                return Task.FromResult(reply);
            }
        }
    }
}
