using System.Globalization;
using System.Security.Cryptography;

namespace MiniMartPOS.Core.Security;

public static class PasswordHasher
{
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int LegacyIterations = 100_000;

    /// <summary>OWASP recommended PBKDF2-HMAC-SHA256 iteration count.</summary>
    public const int DefaultIterations = 600_000;

    internal static int Iterations { get; set; } = DefaultIterations;

    public static string HashPassword(string password)
    {
        var iterations = Iterations;
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, KeySize);
        return $"v2:{iterations}:{Convert.ToHexStringLower(salt)}:{Convert.ToHexStringLower(hash)}";
    }

    public static bool VerifyPassword(string password, string storedHash)
    {
        if (string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        var parts = storedHash.Split(':');
        int iterations;
        string saltHex;
        string hashHex;

        if (parts.Length == 4 && string.Equals(parts[0], "v2", StringComparison.Ordinal))
        {
            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out iterations) ||
                iterations < 1_000 ||
                iterations > 5_000_000)
            {
                return false;
            }
            saltHex = parts[2];
            hashHex = parts[3];
        }
        else if (parts.Length == 2)
        {
            iterations = LegacyIterations;
            saltHex = parts[0];
            hashHex = parts[1];
        }
        else
        {
            return false;
        }

        byte[] salt;
        byte[] expectedHash;
        try
        {
            salt = Convert.FromHexString(saltHex);
            expectedHash = Convert.FromHexString(hashHex);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length != SaltSize || expectedHash.Length != KeySize)
        {
            return false;
        }

        var actualHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, KeySize);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }
}
