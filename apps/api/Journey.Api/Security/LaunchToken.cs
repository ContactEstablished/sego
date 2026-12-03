using System.Security.Cryptography;

namespace Journey.Api.Security;

/// <summary>Per-launch random secret. Printed once on the READY line, then carried in an HttpOnly cookie.</summary>
public sealed class LaunchToken
{
    public const string CookieName = "journey_token";
    public const string HeaderName = "X-Journey-Token";
    public const string QueryName = "t";

    public LaunchToken() : this(RandomNumberGenerator.GetHexString(64, lowercase: true)) { }

    public LaunchToken(string value) => Value = value;

    public string Value { get; }

    public bool Matches(string? candidate) =>
        candidate is not null &&
        CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(candidate),
            System.Text.Encoding.UTF8.GetBytes(Value));
}
