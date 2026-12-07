using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SecureVault.WinForms.Api;

/// <summary>
/// One shared HttpClient wrapper. Keeps the JWT in memory only, sets the Authorization header,
/// and turns every failure into a friendly message instead of an exception.
/// Contains no WinForms code, so it can be unit tested.
/// </summary>
public sealed class ApiClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    public ApiClient(Uri baseAddress, HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.BaseAddress = baseAddress;
        _http.Timeout = TimeSpan.FromSeconds(15);
    }

    public string? Username { get; private set; }
    public string? Role { get; private set; }
    public bool IsLoggedIn => _http.DefaultRequestHeaders.Authorization is not null;
    public Uri BaseAddress => _http.BaseAddress!;

    /// <summary>
    /// Raised when the server answers 401 to an authenticated call (token expired).
    /// It can fire on a thread-pool thread (we use ConfigureAwait(false)), so UI handlers must marshal to the UI thread.
    /// </summary>
    public event Action? SessionExpired;

    public async Task<ApiResult<LoginResponse>> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        var result = await SendAsync<LoginResponse>(HttpMethod.Post, "api/auth/login",
            new { username, password }, raiseSessionExpired: false, ct).ConfigureAwait(false);

        if (result.Success)
        {
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", result.Data!.Token);
            Username = result.Data.Username;
            Role = result.Data.Role;
        }
        return result;
    }

    public void Logout()
    {
        _http.DefaultRequestHeaders.Authorization = null; // the token only ever lived in memory
        Username = null;
        Role = null;
    }

    public Task<ApiResult<List<CredentialItem>>> GetCredentialsAsync(CancellationToken ct = default) =>
        SendAsync<List<CredentialItem>>(HttpMethod.Get, "api/credentials", null, true, ct);

    public Task<ApiResult<RevealResult>> RevealAsync(int credentialId, CancellationToken ct = default) =>
        SendAsync<RevealResult>(HttpMethod.Get, $"api/credentials/{credentialId}/reveal", null, true, ct);

    public Task<ApiResult<AccessRequestItem>> RequestAccessAsync(int credentialId, string reason, int minutes, CancellationToken ct = default) =>
        SendAsync<AccessRequestItem>(HttpMethod.Post, "api/requests",
            new { credentialId, reason, durationMinutes = minutes }, true, ct);

    public Task<ApiResult<List<AccessRequestItem>>> GetMyRequestsAsync(CancellationToken ct = default) =>
        SendAsync<List<AccessRequestItem>>(HttpMethod.Get, "api/requests/mine", null, true, ct);

    public Task<ApiResult<List<AccessRequestItem>>> GetPendingAsync(CancellationToken ct = default) =>
        SendAsync<List<AccessRequestItem>>(HttpMethod.Get, "api/requests/pending", null, true, ct);

    public Task<ApiResult<AccessRequestItem>> ApproveAsync(int requestId, CancellationToken ct = default) =>
        SendAsync<AccessRequestItem>(HttpMethod.Post, $"api/requests/{requestId}/approve", null, true, ct);

    public Task<ApiResult<AccessRequestItem>> RejectAsync(int requestId, CancellationToken ct = default) =>
        SendAsync<AccessRequestItem>(HttpMethod.Post, $"api/requests/{requestId}/reject", null, true, ct);

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, object? body, bool raiseSessionExpired, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (body is not null) request.Content = JsonContent.Create(body, options: JsonOptions);

            using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            var status = (int)response.StatusCode;

            if (response.IsSuccessStatusCode)
            {
                var data = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct).ConfigureAwait(false);
                return data is null
                    ? ApiResult<T>.Fail(status, "The server sent an empty response.")
                    : ApiResult<T>.Ok(data, status);
            }

            var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (status == 401 && raiseSessionExpired) SessionExpired?.Invoke();
            return ApiResult<T>.Fail(status, FriendlyError(status, text));
        }
        catch (HttpRequestException)
        {
            return ApiResult<T>.Fail(0, $"Cannot reach the SecureVault server at {_http.BaseAddress}. Is the API running?");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return ApiResult<T>.Fail(0, "The server took too long to respond. Please try again.");
        }
        catch (JsonException)
        {
            return ApiResult<T>.Fail(0, "The server sent a response this app could not understand.");
        }
    }

    /// <summary>Prefer the server's own message (it is written for humans); fall back to a generic one per status code.</summary>
    internal static string FriendlyError(int status, string body)
    {
        string? message = null, traceId = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
                {
                    var lines = errors.EnumerateObject()
                        .SelectMany(p => p.Value.EnumerateArray().Select(v => v.GetString()))
                        .Where(s => !string.IsNullOrWhiteSpace(s));
                    message = string.Join(" ", lines);
                }
                else if (root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                    message = m.GetString();
                else if (root.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String && status < 500)
                    message = d.GetString();

                if (root.TryGetProperty("traceId", out var t) && t.ValueKind == JsonValueKind.String)
                    traceId = t.GetString();
            }
        }
        catch (JsonException) { /* not JSON, use the generic text below */ }

        if (!string.IsNullOrWhiteSpace(message)) return message!;

        return status switch
        {
            400 => "The request was not valid. Please check what you entered.",
            401 => "Your session has expired or you are not logged in.",
            403 => "You do not have permission to do that.",
            404 => "That item no longer exists.",
            409 => "That action conflicts with the current state. Refresh and try again.",
            >= 500 => "The server had a problem." + (traceId is null ? "" : $" (reference: {traceId})"),
            _ => $"Unexpected response from the server ({status})."
        };
    }

    public void Dispose() => _http.Dispose();
}
