using System.Net;
using System.Text;
using SecureVault.WinForms.Api;

namespace SecureVault.Tests;

public class ApiClientTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public List<HttpRequestMessage> Requests { get; } = [];
        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(_respond(request));
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        private readonly Exception _ex;
        public ThrowingHandler(Exception ex) => _ex = ex;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => throw _ex;
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string json) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private const string LoginJson = """{"token":"abc.def.ghi","expiresAt":"2026-12-08T10:00:00Z","username":"user","role":"User"}""";
    private static readonly Uri Base = new("http://localhost:5130/");

    [Fact]
    public async Task Login_success_stores_identity_and_sends_bearer_token_on_later_calls()
    {
        var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath.EndsWith("/api/auth/login")
            ? Json(HttpStatusCode.OK, LoginJson)
            : Json(HttpStatusCode.OK, "[]"));
        using var api = new ApiClient(Base, handler);

        var login = await api.LoginAsync("user", "User@123");
        var list = await api.GetCredentialsAsync();

        Assert.True(login.Success);
        Assert.Equal("user", api.Username);
        Assert.Equal("User", api.Role);
        Assert.True(api.IsLoggedIn);
        Assert.True(list.Success);
        Assert.Equal("Bearer", handler.Requests[1].Headers.Authorization!.Scheme);
        Assert.Equal("abc.def.ghi", handler.Requests[1].Headers.Authorization!.Parameter);
        Assert.Null(handler.Requests[0].Headers.Authorization); // the login call itself has no token
    }

    [Fact]
    public async Task Failed_login_shows_server_message_and_does_not_raise_SessionExpired()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.Unauthorized, """{"message":"Invalid username or password"}"""));
        using var api = new ApiClient(Base, handler);
        var expired = false;
        api.SessionExpired += () => expired = true;

        var result = await api.LoginAsync("user", "wrong");

        Assert.False(result.Success);
        Assert.Equal("Invalid username or password", result.Error);
        Assert.False(api.IsLoggedIn);
        Assert.False(expired);
    }

    [Fact]
    public async Task Logout_clears_token_and_identity()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, LoginJson));
        using var api = new ApiClient(Base, handler);
        await api.LoginAsync("user", "x");

        api.Logout();

        Assert.False(api.IsLoggedIn);
        Assert.Null(api.Username);
        Assert.Null(api.Role);
    }

    [Fact]
    public async Task Unauthorized_on_an_authenticated_call_raises_SessionExpired()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        using var api = new ApiClient(Base, handler);
        var expired = 0;
        api.SessionExpired += () => expired++;

        var result = await api.GetCredentialsAsync();

        Assert.False(result.Success);
        Assert.Equal(401, result.StatusCode);
        Assert.Equal(1, expired);
    }

    [Fact]
    public async Task Forbidden_reveal_returns_status_403_without_throwing()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.Forbidden, """{"message":"You need Admin role or an approved, unexpired access request."}"""));
        using var api = new ApiClient(Base, handler);

        var result = await api.RevealAsync(5);

        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
        Assert.Contains("approved", result.Error);
        Assert.EndsWith("api/credentials/5/reveal", handler.Requests[0].RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Validation_errors_are_joined_into_one_readable_message()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.BadRequest,
            """{"title":"One or more validation errors occurred.","status":400,"errors":{"DurationMinutes":["The field DurationMinutes must be between 5 and 480."],"Reason":["The Reason field is required."]}}"""));
        using var api = new ApiClient(Base, handler);

        var result = await api.RequestAccessAsync(1, "", 4);

        Assert.Equal(400, result.StatusCode);
        Assert.Contains("between 5 and 480", result.Error);
        Assert.Contains("Reason field is required", result.Error);
    }

    [Fact]
    public async Task Server_error_hides_internal_detail_but_keeps_trace_id()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.InternalServerError,
            """{"status":500,"title":"An unexpected error occurred.","detail":"The computed authentication tag did not match","traceId":"abc123"}"""));
        using var api = new ApiClient(Base, handler);

        var result = await api.GetCredentialsAsync();

        Assert.Equal(500, result.StatusCode);
        Assert.DoesNotContain("authentication tag", result.Error);
        Assert.Contains("abc123", result.Error);
    }

    [Fact]
    public async Task Conflict_from_approve_shows_the_server_detail()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.Conflict, """{"status":409,"detail":"Request is already Approved."}"""));
        using var api = new ApiClient(Base, handler);

        var result = await api.ApproveAsync(3);

        Assert.Equal(409, result.StatusCode);
        Assert.Equal("Request is already Approved.", result.Error);
    }

    [Fact]
    public async Task Unreachable_server_gives_a_friendly_message_instead_of_an_exception()
    {
        using var api = new ApiClient(Base, new ThrowingHandler(new HttpRequestException("refused")));

        var result = await api.LoginAsync("a", "b");

        Assert.False(result.Success);
        Assert.Equal(0, result.StatusCode);
        Assert.Contains("Cannot reach", result.Error);
        Assert.Contains("localhost:5130", result.Error);
    }

    [Fact]
    public async Task Timeout_gives_a_friendly_message()
    {
        using var api = new ApiClient(Base, new ThrowingHandler(new TaskCanceledException("timeout")));

        var result = await api.GetCredentialsAsync();

        Assert.Contains("too long", result.Error);
    }

    [Fact]
    public async Task Cancelling_the_call_yourself_is_not_reported_as_a_timeout()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var api = new ApiClient(Base, new ThrowingHandler(new TaskCanceledException("cancelled", null, cts.Token)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.GetCredentialsAsync(cts.Token));
    }

    [Fact]
    public async Task Non_json_response_does_not_crash()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>bad gateway</html>") });
        using var api = new ApiClient(Base, handler);

        var result = await api.GetCredentialsAsync();

        Assert.Equal(502, result.StatusCode);
        Assert.Contains("server had a problem", result.Error);
    }
}
