using System.Security.Cryptography;
using System.Text;

namespace RemlexonStudio.Core.Configuration;

/// <summary>
/// Encrypts the settings and connections files (they hold saved passwords), as Base64 text.
/// Windows: DPAPI for the current user. Elsewhere: AES-GCM with a random key in the settings folder,
/// which only the user can open (folder 700, key file 600).
/// </summary>
internal static class DataProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private static readonly string KeyFilePath = Path.Combine(Constants.CacheLocation, "key");

    private static byte[] _key;

    public static string Protect(string plainText)
    {
        var data = Encoding.UTF8.GetBytes(plainText);

        if (OperatingSystem.IsWindows())
        {
            return Convert.ToBase64String(ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser));
        }

        // nonce | tag | ciphertext
        var result = new byte[NonceSize + TagSize + data.Length];
        var nonce = result.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(GetKey(create: true), TagSize);
        aes.Encrypt(nonce, data, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize));

        return Convert.ToBase64String(result);
    }

    public static string Unprotect(string cipherText)
    {
        var data = Convert.FromBase64String(cipherText);

        if (OperatingSystem.IsWindows())
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser));
        }

        if (data.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("The data is too short.");
        }

        var plain = new byte[data.Length - NonceSize - TagSize];

        // A missing key throws CryptographicException, which the callers treat as an unreadable file.
        using var aes = new AesGcm(GetKey(create: false), TagSize);
        aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), plain);

        return Encoding.UTF8.GetString(plain);
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static byte[] GetKey(bool create)
    {
        if (_key is not null)
        {
            return _key;
        }

        if (File.Exists(KeyFilePath))
        {
            var key = File.ReadAllBytes(KeyFilePath);

            if (key.Length != 32)
            {
                throw new CryptographicException("The key file is damaged.");
            }

            return _key = key;
        }

        if (!create)
        {
            throw new CryptographicException("The key file is missing.");
        }

        // Only the user may open the folder (it may already exist, with wider rights) and read the key.
        const UnixFileMode userOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(Constants.CacheLocation, userOnly);
        File.SetUnixFileMode(Constants.CacheLocation, userOnly);

        var newKey = RandomNumberGenerator.GetBytes(32);

        using (var stream = new FileStream(KeyFilePath, new FileStreamOptions
               {
                   Mode = FileMode.CreateNew,
                   Access = FileAccess.Write,
                   UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
               }))
        {
            stream.Write(newKey);
        }

        return _key = newKey;
    }
}
