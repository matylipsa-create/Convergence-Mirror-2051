using System;
using System.Security.Cryptography;
using System.Text;

namespace Sinerys.Core.Persistence;

public static class SaveAuthenticator
{
    private const string HmacKey = "ConvergenceMirror2051-AntiTamper-v1";
    private const string HmacMarker = "\n#HMAC:";
    private static readonly byte[] KeyBytes = Encoding.UTF8.GetBytes(HmacKey);

    public static string ComputeHmac(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using HMACSHA256 hmac = new(KeyBytes);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    public static string AppendHmac(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return $"{json}{HmacMarker}{ComputeHmac(json)}";
    }

    public static bool VerifyHmac(string json, string expectedHmac)
    {
        if (json is null || string.IsNullOrWhiteSpace(expectedHmac))
            return false;

        try
        {
            byte[] expected = Convert.FromHexString(expectedHmac);
            byte[] actual = Convert.FromHexString(ComputeHmac(json));
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static bool TryExtractPayload(
        string storedContent,
        out string json,
        out bool isAuthenticated,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(storedContent);
        int markerIndex = storedContent.LastIndexOf(HmacMarker, StringComparison.Ordinal);
        if (markerIndex < 0)
        {
            json = storedContent;
            isAuthenticated = false;
            error = string.Empty;
            return true;
        }

        json = storedContent[..markerIndex];
        string expectedHmac = storedContent[(markerIndex + HmacMarker.Length)..];
        isAuthenticated = true;
        if (!VerifyHmac(json, expectedHmac))
        {
            error = "HMAC validation failed.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
