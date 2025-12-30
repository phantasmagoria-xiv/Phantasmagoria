using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Phantasmagoria.Core.Lantern;

public sealed class LanternClient(HttpClient http, Func<DateTimeOffset> now)
{
    private static readonly TimeSpan RenewalMargin = TimeSpan.FromMinutes(1);
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private sealed record Claim(string Status, string? RefreshSecret);

    private sealed record AccessGranted(string AccessToken, int ExpiresInSeconds);

    private sealed record Refusal(string? Error);

    private string? accessToken;
    private DateTimeOffset accessExpires;

    public string? RefreshSecret
    {
        get;
        set
        {
            field = value;
            accessToken = null;
        }
    }

    public Task<LinkStarted> StartLinkAsync(CancellationToken cancellation) =>
        SendAsync<LinkStarted>(HttpMethod.Post, "devices/link", null, authorised: false, cancellation);

    public async Task<string?> ClaimLinkAsync(string deviceSecret, CancellationToken cancellation)
    {
        var claim = await SendAsync<Claim>(HttpMethod.Post, "devices/claim", new { deviceSecret }, authorised: false, cancellation);
        return claim.Status == "linked" ? claim.RefreshSecret : null;
    }

    public async Task ForgetThisDeviceAsync(string refreshSecret, CancellationToken cancellation)
    {
        using var response = await http.PostAsJsonAsync("v1/api/devices/unlink", new { refreshSecret }, Wire, cancellation);
        await ThrowIfRefusedAsync(response, cancellation);
    }

    public Task<Me> DescribeMeAsync(CancellationToken cancellation) =>
        SendAsync<Me>(HttpMethod.Get, "me", null, authorised: true, cancellation);

    public Task<TroupeMembership> RedeemTroupeInviteAsync(string code, CancellationToken cancellation) =>
        SendAsync<TroupeMembership>(HttpMethod.Post, "troupe-invites/redeem", new { code }, authorised: true, cancellation);

    public Task<Venue> RegisterVenueAsync(Guid troupeId, string name, HouseAddress house, VenueYard? yard, CancellationToken cancellation) =>
        SendAsync<Venue>(HttpMethod.Post, $"troupes/{troupeId}/venues", new { name, house, yard }, authorised: true, cancellation);

    public Task<IReadOnlyList<VenueSighting>> LookUpAsync(string hash, CancellationToken cancellation) =>
        SendAsync<IReadOnlyList<VenueSighting>>(HttpMethod.Post, "venues/lookup", new { hash }, authorised: true, cancellation);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, bool authorised, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(method, path, body, authorised, cancellation);
        if (authorised && response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        return await response.Content.ReadFromJsonAsync<T>(Wire, cancellation)
            ?? throw new LanternException("Lantern sent an empty answer.");
    }

    // A token Lantern no longer accepts, after a restart for instance, is replaced once before the link is given up as lost.
    private async Task<HttpResponseMessage> SendWithACurrentTokenAsync(HttpMethod method, string path, object? body, bool authorised, CancellationToken cancellation)
    {
        var mayHoldAStaleToken = authorised && accessToken is not null;
        var response = await SendOnceAsync(method, path, body, authorised, cancellation);
        if (!mayHoldAStaleToken || response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        response.Dispose();
        accessToken = null;
        return await SendOnceAsync(method, path, body, authorised, cancellation);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(HttpMethod method, string path, object? body, bool authorised, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(method, $"v1/api/{path}");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Wire);
        }

        if (authorised)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await CurrentAccessTokenAsync(cancellation));
        }

        return await http.SendAsync(request, cancellation);
    }

    private async Task<string> CurrentAccessTokenAsync(CancellationToken cancellation)
    {
        if (accessToken is not null && now() < accessExpires - RenewalMargin)
        {
            return accessToken;
        }

        if (RefreshSecret is not { } refreshSecret)
        {
            throw new NotLinkedException();
        }

        using var response = await http.PostAsJsonAsync("v1/api/devices/token", new { refreshSecret }, Wire, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        var granted = await response.Content.ReadFromJsonAsync<AccessGranted>(Wire, cancellation)
            ?? throw new LanternException("Lantern sent an empty answer.");
        accessExpires = now() + TimeSpan.FromSeconds(granted.ExpiresInSeconds);
        return accessToken = granted.AccessToken;
    }

    private static async Task ThrowIfRefusedAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var reason = await ReadRefusalAsync(response, cancellation);
        throw new LanternException(reason ?? $"Lantern answered {(int)response.StatusCode}.");
    }

    private static async Task<string?> ReadRefusalAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<Refusal>(Wire, cancellation))?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
