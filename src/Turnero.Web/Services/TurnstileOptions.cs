namespace Turnero.Web.Services;

public sealed class TurnstileOptions
{
    public const string SectionName = "Turnstile";

    public bool Enabled { get; set; }

    public string SiteKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string Hostname { get; set; } = string.Empty;

    public List<string> AllowedHostnames { get; set; } = [];
}
