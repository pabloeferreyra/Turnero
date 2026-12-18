using System.Net.Http;
using System.Text.Json;

namespace Turnero.Web.Services;

public sealed class TurnstileVerificationService(
    IHttpClientFactory httpClientFactory,
    IOptions<TurnstileOptions> options,
    ILogger<TurnstileVerificationService> logger) : ITurnstileVerificationService
{
    public const string HttpClientName = "Turnstile";

    private static readonly Uri SiteVerifyUri =
        new("https://challenges.cloudflare.com/turnstile/v0/siteverify");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<TurnstileVerificationResult> VerifyAsync(
        string? token,
        CancellationToken cancellationToken = default)
    {
        var settings = options.Value;

        if (!settings.Enabled)
        {
            return new TurnstileVerificationResult(TurnstileVerificationOutcome.Disabled);
        }

        var secretKey = settings.SecretKey?.Trim();

        var allowedHostnames = settings.AllowedHostnames
            .Where(hostname => !string.IsNullOrWhiteSpace(hostname))
            .Select(hostname => hostname.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (string.IsNullOrWhiteSpace(secretKey) || allowedHostnames.Length == 0)
        {
            logger.LogError(
                "Turnstile is enabled but SecretKey or allowed Hostnames are not configured. Verification is rejected.");
            return new TurnstileVerificationResult(TurnstileVerificationOutcome.Misconfigured);
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return new TurnstileVerificationResult(TurnstileVerificationOutcome.MissingToken);
        }

        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["secret"] = secretKey,
                ["response"] = token.Trim()
            });

            using var response = await client.PostAsync(SiteVerifyUri, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Turnstile verification returned HTTP status {StatusCode}.",
                    (int)response.StatusCode);
                return new TurnstileVerificationResult(TurnstileVerificationOutcome.Unavailable);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var verification = await JsonSerializer.DeserializeAsync<SiteVerifyResponse>(
                stream, JsonOptions, cancellationToken);

            if (verification is null || !verification.Success)
            {
                return new TurnstileVerificationResult(TurnstileVerificationOutcome.Invalid);
            }

            if (string.IsNullOrWhiteSpace(verification.Hostname)
                || !allowedHostnames.Contains(
                    verification.Hostname.Trim(),
                    StringComparer.OrdinalIgnoreCase))
            {
                return new TurnstileVerificationResult(TurnstileVerificationOutcome.Invalid);
            }

            return new TurnstileVerificationResult(TurnstileVerificationOutcome.Verified);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Turnstile verification timed out or was cancelled.");
            return new TurnstileVerificationResult(TurnstileVerificationOutcome.Unavailable);
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Turnstile verification request failed.");
            return new TurnstileVerificationResult(TurnstileVerificationOutcome.Unavailable);
        }
        catch (JsonException)
        {
            logger.LogWarning("Turnstile verification response could not be parsed.");
            return new TurnstileVerificationResult(TurnstileVerificationOutcome.Unavailable);
        }
        catch (NotSupportedException)
        {
            logger.LogWarning("Turnstile verification response format is not supported.");
            return new TurnstileVerificationResult(TurnstileVerificationOutcome.Unavailable);
        }
    }

    private sealed class SiteVerifyResponse
    {
        public bool Success { get; set; }

        public string? Hostname { get; set; }
    }
}
