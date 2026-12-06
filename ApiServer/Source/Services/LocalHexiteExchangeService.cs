using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ApiServer.Auth;
using ApiServer.Config;
using Microsoft.Extensions.Options;
using SpacetimeDB;

namespace ApiServer.Services;

public sealed class LocalHexiteExchangeService(
    IOptions<AppSettings> appSettings,
    GlobalModuleService globalModuleService,
    IAuthTokenValidator authTokenValidator,
    HttpClient httpClient,
    ILogger<LocalHexiteExchangeService> logger)
{
    public static bool IsLocal(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } address &&
        IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address) &&
        Uri.TryCreate($"{context.Request.Scheme}://{context.Request.Host}", UriKind.Absolute, out var uri) && uri.IsLoopback;

    public async Task<IResult> ClaimAsync(HttpContext context, int itemId)
    {
        if (!IsLocal(context))
            return Results.NotFound();

        if (!AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var auth) ||
            !auth.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase))
            return Results.Unauthorized();

        var identity = await authTokenValidator.GetVerifiedIdentityAsync(auth.Parameter, context.RequestAborted);
        if (identity == null)
            return Results.Unauthorized();

        var db = globalModuleService.Connection.Db;
        var pack = db.HexiteExchangeEntryDesc.Id.Find(itemId);
        if (pack == null || pack.ShardAmount == 0 || pack.ShardAmount > int.MaxValue)
            return Results.BadRequest("Unknown Hexite pack.");

        var player = db.UserState.Identity.Find(Identity.FromHexString(identity));
        if (player == null || db.SignedInPlayerState.EntityId.Find(player.EntityId) == null)
            return Results.BadRequest("Sign in to claim Hexite.");

        // Use the existing admin reducer. The caller can only claim the configured amount for their own identity.
        var settings = appSettings.Value;
        var url = $"{settings.GlobalModuleUri!.TrimEnd('/')}/v1/database/{Uri.EscapeDataString(settings.GlobalModuleName!)}/call/admin_grant_shards";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = CreateGrantContent(identity, (int)pack.ShardAmount)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GlobalModuleAuthToken);
        using var response = await httpClient.SendAsync(request, context.RequestAborted);
        if (response.IsSuccessStatusCode)
            return Results.NoContent();

        logger.LogWarning("Local Hexite grant reducer rejected the request with HTTP {StatusCode}", (int)response.StatusCode);
        return Results.StatusCode(StatusCodes.Status502BadGateway);
    }

    public static HttpContent CreateGrantContent(string identity, int amount)
    {
        // SpacetimeDB's reducer endpoint rejects application/json with a charset parameter.
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new object[] { identity, amount }));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }
}
