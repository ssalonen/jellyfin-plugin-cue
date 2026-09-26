using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Jellyfin.Plugin.Cue.Playback;

/// <summary>
/// Signs and checks the tokens that stand in for authentication on the loopback hop.
/// </summary>
public sealed class SliceTokenSigner
{
    private readonly object _keyLock = new();
    private byte[]? _key;

    /// <summary>
    /// Signs a token.
    /// </summary>
    /// <param name="token">The token to sign.</param>
    /// <returns>A URL-safe string.</returns>
    public string Sign(SliceToken token)
    {
        var payload = Encoding.UTF8.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"{token.ItemId:N}|{token.StartSample}|{token.EndSample}|{token.ExpiresUnix}|{token.AudioPath}"));

        var signature = HMACSHA256.HashData(Key(), payload);
        return string.Concat(Base64Url(payload), ".", Base64Url(signature));
    }

    /// <summary>
    /// Checks a token and reads it back.
    /// </summary>
    /// <param name="value">The signed string.</param>
    /// <param name="now">The current time.</param>
    /// <param name="token">The token that was read.</param>
    /// <returns>True when the signature matches and the token has not expired.</returns>
    public bool TryValidate(string? value, DateTimeOffset now, out SliceToken token)
    {
        token = default;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var dot = value.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0 || dot == value.Length - 1)
        {
            return false;
        }

        byte[] payload;
        byte[] signature;
        try
        {
            payload = FromBase64Url(value[..dot]);
            signature = FromBase64Url(value[(dot + 1)..]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(signature, HMACSHA256.HashData(Key(), payload)))
        {
            return false;
        }

        var parts = Encoding.UTF8.GetString(payload).Split('|', 5);
        if (parts.Length != 5
            || !Guid.TryParseExact(parts[0], "N", out var itemId)
            || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var start)
            || !long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var end)
            || !long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expires))
        {
            return false;
        }

        if (expires <= now.ToUnixTimeSeconds() || end <= start)
        {
            return false;
        }

        token = new SliceToken(itemId, parts[4], start, end, expires);
        return true;
    }

    private static string Base64Url(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight(padded.Length + ((4 - (padded.Length % 4)) % 4), '='));
    }

    private byte[] Key()
    {
        lock (_keyLock)
        {
            if (_key is not null)
            {
                return _key;
            }

            var plugin = Plugin.Instance;
            var configured = plugin?.Configuration.SigningKey;
            if (!string.IsNullOrEmpty(configured))
            {
                try
                {
                    _key = Convert.FromBase64String(configured);
                    return _key;
                }
                catch (FormatException)
                {
                    _key = null;
                }
            }

            _key = RandomNumberGenerator.GetBytes(32);
            if (plugin is not null)
            {
                plugin.Configuration.SigningKey = Convert.ToBase64String(_key);
                plugin.SaveConfiguration();
            }

            return _key;
        }
    }
}
