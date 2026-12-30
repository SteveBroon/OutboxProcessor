using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using OutboxProcessor.Options;

namespace OutboxProcessor.Security;

/// <summary>Decrypts AES-256-CBC (PKCS7) values stored as Base64(IV + ciphertext).</summary>
public sealed class AesConnectionStringDecryptor(IOptions<EncryptionOptions> options)
    : IConnectionStringDecryptor
{
    private const int IvLength = 16;

    // Throws on invalid bytes rather than passing garbage on as a connection string.
    private static readonly UTF8Encoding Utf8 =
        new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly byte[] _key = Convert.FromBase64String(options.Value.Key);

    public string Decrypt(string encryptedConnectionString)
    {
        var data = Convert.FromBase64String(encryptedConnectionString);
        if (data.Length <= IvLength)
        {
            throw new CryptographicException("The encrypted connection string is too short.");
        }

        using var aes = Aes.Create();
        aes.Key = _key;

        return Utf8.GetString(aes.DecryptCbc(data.AsSpan(IvLength), data.AsSpan(0, IvLength)));
    }
}
