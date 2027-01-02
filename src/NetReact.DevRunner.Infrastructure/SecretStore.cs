using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;

namespace NetReact.DevRunner.Infrastructure;

public class SecretStore : ISecretStore
{
    private readonly string _storagePath;

    public SecretStore(string storagePath)
    {
        _storagePath = storagePath;
    }

    public void SetSecret(string key, string value)
    {
        ValidateKey(key);
        Directory.CreateDirectory(_storagePath);
        byte[] data = Encoding.UTF8.GetBytes(value);
        byte[] protectedData = Protect(data);
        File.WriteAllBytes(GetFilePath(key), protectedData);
    }

    public string? GetSecret(string key)
    {
        ValidateKey(key);
        string filePath = GetFilePath(key);
        if (!File.Exists(filePath)) return null;

        byte[] protectedData = File.ReadAllBytes(filePath);
        byte[] data = Unprotect(protectedData);

        return Encoding.UTF8.GetString(data);
    }

    private string GetFilePath(string key) => Path.Combine(_storagePath, $"{key}.secret");

    private byte[] Protect(byte[] data)
    {
        if (OperatingSystem.IsWindows())
        {
            return ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
        }
        var key = GetOrCreateAesKey();
        byte[] nonce = RandomNumberGenerator.GetBytes(12);
        byte[] tag = new byte[16];
        byte[] cipherText = new byte[data.Length];
        using var aes = new AesGcm(key, tagSizeInBytes: 16);
        aes.Encrypt(nonce, data, cipherText, tag);

        byte[] envelope = new byte[4 + nonce.Length + tag.Length + cipherText.Length];
        Encoding.ASCII.GetBytes("NRDS").CopyTo(envelope, 0);
        nonce.CopyTo(envelope, 4);
        tag.CopyTo(envelope, 16);
        cipherText.CopyTo(envelope, 32);
        return envelope;
    }

    private byte[] Unprotect(byte[] protectedData)
    {
        if (OperatingSystem.IsWindows())
        {
            return ProtectedData.Unprotect(protectedData, null, DataProtectionScope.CurrentUser);
        }
        if (protectedData.Length < 32 + 1 || Encoding.ASCII.GetString(protectedData, 0, 4) != "NRDS")
        {
            throw new CryptographicException("Invalid encrypted secret envelope.");
        }

        var key = GetOrCreateAesKey();
        byte[] nonce = protectedData[4..16];
        byte[] tag = protectedData[16..32];
        byte[] cipherText = protectedData[32..];
        byte[] plainText = new byte[cipherText.Length];
        using var aes = new AesGcm(key, tagSizeInBytes: 16);
        aes.Decrypt(nonce, cipherText, tag, plainText);
        return plainText;
    }

    private byte[] GetOrCreateAesKey()
    {
        var keyPath = Path.Combine(_storagePath, ".master.key");
        if (!Directory.Exists(_storagePath)) Directory.CreateDirectory(_storagePath);
        var mutexName = "NetReact.SecretStore." +
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                Encoding.UTF8.GetBytes(Path.GetFullPath(_storagePath))));
        using var mutex = new Mutex(false, mutexName);
        mutex.WaitOne();
        try
        {
            if (File.Exists(keyPath))
            {
                return UnprotectAesKey(File.ReadAllBytes(keyPath));
            }

            var newKey = RandomNumberGenerator.GetBytes(32);
            var envelope = ProtectAesKey(newKey);
            var tempPath = $"{keyPath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(tempPath, envelope);
            if (!OperatingSystem.IsWindows())
            {
                try { File.SetUnixFileMode(tempPath, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
                catch (PlatformNotSupportedException) { }
            }
            try
            {
                File.Move(tempPath, keyPath);
            }
            catch (IOException) when (File.Exists(keyPath))
            {
                File.Delete(tempPath);
                return UnprotectAesKey(File.ReadAllBytes(keyPath));
            }
            return newKey;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private static byte[] ProtectAesKey(byte[] key)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] nonce = RandomNumberGenerator.GetBytes(12);
        byte[] tag = new byte[16];
        byte[] cipherText = new byte[key.Length];
        byte[] derivedKey = Rfc2898DeriveBytes.Pbkdf2(GetUserIdentity(), salt, 100_000, HashAlgorithmName.SHA256, 32);
        using var aes = new AesGcm(derivedKey, tagSizeInBytes: 16);
        aes.Encrypt(nonce, key, cipherText, tag);

        var envelope = new byte[4 + 16 + 12 + 16 + cipherText.Length];
        Encoding.ASCII.GetBytes("NRMK").CopyTo(envelope, 0);
        salt.CopyTo(envelope, 4);
        nonce.CopyTo(envelope, 20);
        tag.CopyTo(envelope, 32);
        cipherText.CopyTo(envelope, 48);
        return envelope;
    }

    private static byte[] UnprotectAesKey(byte[] envelope)
    {
        if (envelope.Length != 80 || Encoding.ASCII.GetString(envelope, 0, 4) != "NRMK")
            throw new CryptographicException("Invalid encrypted master key.");

        byte[] salt = envelope[4..20];
        byte[] nonce = envelope[20..32];
        byte[] tag = envelope[32..48];
        byte[] cipherText = envelope[48..80];
        byte[] key = new byte[cipherText.Length];
        byte[] derivedKey = Rfc2898DeriveBytes.Pbkdf2(GetUserIdentity(), salt, 100_000, HashAlgorithmName.SHA256, 32);
        using var aes = new AesGcm(derivedKey, tagSizeInBytes: 16);
        aes.Decrypt(nonce, cipherText, tag, key);
        return key;
    }

    private static byte[] GetUserIdentity()
    {
        var identity = $"{Environment.MachineName}\0{Environment.UserName}\0NetReact.DevRunner.Secrets";
        return Encoding.UTF8.GetBytes(identity);
    }

    private static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)
            || key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || key is "." or "..")
        {
            throw new ArgumentException("The secret key is not a valid file name.", nameof(key));
        }
    }
}
