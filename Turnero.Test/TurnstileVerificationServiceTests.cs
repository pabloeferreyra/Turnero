using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turnero.Web.Services;
using Xunit;

namespace Turnero.Test;

public class TurnstileVerificationServiceTests
{
    private const string SecretKey = "test-secret-key";
    private const string Hostname = "turnoscqui.rinconsoftware.cloud";

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public HttpRequestMessage? LastRequest { get; private set; }

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            LastRequest = request;
            LastBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return await handler(request, cancellationToken);
        }
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    }

    private static TurnstileOptions EnabledOptions() => new()
    {
        Enabled = true,
        SecretKey = SecretKey,
        AllowedHostnames = [Hostname]
    };

    private static TurnstileVerificationService CreateService(
        StubHttpMessageHandler handler,
        TurnstileOptions? options = null) =>
        new(
            new StubHttpClientFactory(handler),
            Options.Create(options ?? EnabledOptions()),
            NullLogger<TurnstileVerificationService>.Instance);

    private static HttpResponseMessage JsonResponse(
        string json,
        HttpStatusCode statusCode = HttpStatusCode.OK) =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static StubHttpMessageHandler RespondSuccess() =>
        new((_, _) => Task.FromResult(
            JsonResponse($$"""{"success":true,"hostname":"{{Hostname}}"}""")));

    [Fact]
    public async Task ValidTokenAndMatchingHostnameIsVerified()
    {
        var handler = RespondSuccess();
        var service = CreateService(handler);

        var result = await service.VerifyAsync("valid-token");

        Assert.Equal(TurnstileVerificationOutcome.Verified, result.Outcome);
        Assert.True(result.IsAllowed);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(HttpMethod.Post, handler.LastRequest?.Method);
        Assert.Equal(
            "https://challenges.cloudflare.com/turnstile/v0/siteverify",
            handler.LastRequest?.RequestUri?.ToString());
        Assert.Contains($"secret={SecretKey}", handler.LastBody);
        Assert.Contains("response=valid-token", handler.LastBody);
    }

    [Fact]
    public async Task InvalidTokenIsRejected()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            JsonResponse("""{"success":false,"error-codes":["invalid-input-response"]}""")));
        var service = CreateService(handler);

        var result = await service.VerifyAsync("invalid-token");

        Assert.Equal(TurnstileVerificationOutcome.Invalid, result.Outcome);
        Assert.False(result.IsAllowed);
    }

    [Fact]
    public async Task ExpiredTokenIsRejected()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            JsonResponse("""{"success":false,"error-codes":["timeout-or-duplicate"]}""")));
        var service = CreateService(handler);

        var result = await service.VerifyAsync("expired-token");

        Assert.Equal(TurnstileVerificationOutcome.Invalid, result.Outcome);
        Assert.False(result.IsAllowed);
    }

    [Fact]
    public async Task ReusedTokenIsRejectedOnSecondVerification()
    {
        var call = 0;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            call++;
            return Task.FromResult(call == 1
                ? JsonResponse($$"""{"success":true,"hostname":"{{Hostname}}"}""")
                : JsonResponse("""{"success":false,"error-codes":["timeout-or-duplicate"]}"""));
        });
        var service = CreateService(handler);

        var first = await service.VerifyAsync("one-time-token");
        var second = await service.VerifyAsync("one-time-token");

        Assert.Equal(TurnstileVerificationOutcome.Verified, first.Outcome);
        Assert.Equal(TurnstileVerificationOutcome.Invalid, second.Outcome);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task HostnameMismatchIsRejected()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            JsonResponse("""{"success":true,"hostname":"other.example.com"}""")));
        var service = CreateService(handler);

        var result = await service.VerifyAsync("valid-token");

        Assert.Equal(TurnstileVerificationOutcome.Invalid, result.Outcome);
        Assert.False(result.IsAllowed);
    }

    [Fact]
    public async Task CloudflareHttpErrorIsRejectedAsUnavailable()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            JsonResponse("""{"success":true}""", HttpStatusCode.InternalServerError)));
        var service = CreateService(handler);

        var result = await service.VerifyAsync("valid-token");

        Assert.Equal(TurnstileVerificationOutcome.Unavailable, result.Outcome);
        Assert.False(result.IsAllowed);
        Assert.True(result.IsUnavailable);
    }

    [Fact]
    public async Task ConnectionErrorIsRejectedAsUnavailable()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("connection failed"));
        var service = CreateService(handler);

        var result = await service.VerifyAsync("valid-token");

        Assert.Equal(TurnstileVerificationOutcome.Unavailable, result.Outcome);
        Assert.False(result.IsAllowed);
    }

    [Fact]
    public async Task TimeoutIsRejectedAsUnavailable()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new TaskCanceledException("timeout"));
        var service = CreateService(handler);

        var result = await service.VerifyAsync("valid-token");

        Assert.Equal(TurnstileVerificationOutcome.Unavailable, result.Outcome);
        Assert.False(result.IsAllowed);
    }

    [Fact]
    public async Task MalformedResponseIsRejectedAsUnavailable()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            JsonResponse("not-json")));
        var service = CreateService(handler);

        var result = await service.VerifyAsync("valid-token");

        Assert.Equal(TurnstileVerificationOutcome.Unavailable, result.Outcome);
        Assert.False(result.IsAllowed);
    }

    [Fact]
    public async Task DisabledTurnstileDoesNotCallCloudflare()
    {
        var handler = RespondSuccess();
        var service = CreateService(handler, new TurnstileOptions { Enabled = false });

        var result = await service.VerifyAsync(null);

        Assert.Equal(TurnstileVerificationOutcome.Disabled, result.Outcome);
        Assert.True(result.IsAllowed);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task MissingTokenIsRejectedWithoutCallingCloudflare()
    {
        var handler = RespondSuccess();
        var service = CreateService(handler);

        var result = await service.VerifyAsync(null);

        Assert.Equal(TurnstileVerificationOutcome.MissingToken, result.Outcome);
        Assert.False(result.IsAllowed);
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("", Hostname)]
    [InlineData(SecretKey, "")]
    public async Task IncompleteConfigurationIsRejectedWithoutCallingCloudflare(
        string secretKey,
        string hostname)
    {
        var handler = RespondSuccess();
        var service = CreateService(handler, new TurnstileOptions
        {
            Enabled = true,
            SecretKey = secretKey,
            AllowedHostnames = [hostname]
        });

        var result = await service.VerifyAsync("valid-token");

        Assert.Equal(TurnstileVerificationOutcome.Misconfigured, result.Outcome);
        Assert.False(result.IsAllowed);
        Assert.True(result.IsUnavailable);
        Assert.Equal(0, handler.Calls);
    }
}
