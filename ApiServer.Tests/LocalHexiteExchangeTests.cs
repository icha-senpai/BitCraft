using System.Net;
using ApiServer.Config;
using ApiServer.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ApiServer.Tests;

public class LocalHexiteExchangeTests
{
    [Theory]
    [InlineData("127.0.0.1", "localhost:8080", true)]
    [InlineData("::ffff:127.0.0.1", "127.0.0.1:8080", true)]
    [InlineData("::1", "[::1]:8080", true)]
    [InlineData("192.168.1.10", "localhost:8080", false)]
    [InlineData("127.0.0.1", "example.com", false)]
    public void LocalClaim_RequiresLoopbackClientAndHost(string ip, string host, bool allowed)
    {
        Assert.Equal(allowed, LocalHexiteExchangeService.IsLocal(Context(ip, host)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Basic abc123")]
    [InlineData("Bearer not-a-jwt")]
    public async Task Claim_RejectsInvalidAuthenticationBeforeLookingUpPack(string? authorization)
    {
        var tokens = new TestTokens();
        var context = Context("127.0.0.1", "localhost:8080");
        if (authorization != null)
            context.Request.Headers.Authorization = authorization;
        var service = new LocalHexiteExchangeService(null!, null!, tokens.CreateValidator(), null!,
            NullLogger<LocalHexiteExchangeService>.Instance);

        var result = await service.ClaimAsync(context, 1);

        Assert.Equal(StatusCodes.Status401Unauthorized, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }

    [Fact]
    public async Task GrantContent_UsesTheReducerEndpointsExactMediaTypeAndArguments()
    {
        using var content = LocalHexiteExchangeService.CreateGrantContent("identity", 2500);

        Assert.Equal("application/json", content.Headers.ContentType?.ToString());
        Assert.Equal("""["identity",2500]""", await content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("http://127.0.0.1:3100", false, false, true)]
    [InlineData("https://example.com", false, false, false)]
    [InlineData("http://127.0.0.1:3100", true, false, false)]
    [InlineData("http://127.0.0.1:3100", false, true, false)]
    public void Config_RequiresLoopbackAndDisallowsPaidMode(string moduleUrl, bool postgres, bool steam, bool allowed)
    {
        var settings = new AppSettings
        {
            EnableLocalFreeHexite = true,
            EnablePostgres = postgres,
            EnableSteamMicrotransactions = steam,
            GlobalModuleUri = moduleUrl,
            GlobalModuleAuthToken = "test-token",
        };
        Assert.Equal(allowed, new AppSettingsValidator().Validate(null, settings) == ValidateOptionsResult.Success);
    }

    private static DefaultHttpContext Context(string ip, string host)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        context.Request.Scheme = "http";
        context.Request.Host = new HostString(host);
        return context;
    }
}
