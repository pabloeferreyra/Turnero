namespace Turnero.Web.Services;

public enum TurnstileVerificationOutcome
{
    Verified,
    Disabled,
    MissingToken,
    Invalid,
    Misconfigured,
    Unavailable
}

public sealed record TurnstileVerificationResult(TurnstileVerificationOutcome Outcome)
{
    public bool IsAllowed => Outcome is TurnstileVerificationOutcome.Verified
        or TurnstileVerificationOutcome.Disabled;

    public bool IsUnavailable => Outcome is TurnstileVerificationOutcome.Misconfigured
        or TurnstileVerificationOutcome.Unavailable;
}

public interface ITurnstileVerificationService
{
    Task<TurnstileVerificationResult> VerifyAsync(
        string? token,
        CancellationToken cancellationToken = default);
}
