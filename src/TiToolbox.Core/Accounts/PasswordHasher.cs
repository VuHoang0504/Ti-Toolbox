using System.Security.Cryptography;

namespace TiToolbox.Core.Accounts;

public sealed record PasswordHash(byte[] Salt, byte[] Hash, int Iterations);

public static class PasswordHasher
{
    private const int DefaultIterations = 600_000;

    public static PasswordHash Create(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        return new PasswordHash(salt, Derive(password, salt, DefaultIterations), DefaultIterations);
    }

    public static bool Verify(string password, PasswordHash stored) =>
        CryptographicOperations.FixedTimeEquals(Derive(password, stored.Salt, stored.Iterations), stored.Hash);

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
}
