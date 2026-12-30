using System.Security.Cryptography;
using System.Text.Json;
using Jellyfin.Plugin.DiscordPresence.Discord;

namespace Jellyfin.Plugin.DiscordPresence.Accounts;

/// <summary>
/// Encrypts Discord tokens with AES-256-GCM. The random key has its own file, away from the accounts,
/// so a copy of the plugin configuration alone does not reveal any token.
/// </summary>
public sealed class TokenProtector
{
    private const string Prefix = "v1:";
    private const int KeySize = 32;
    private static readonly int _nonceSize = AesGcm.NonceByteSizes.MaxSize;
    private static readonly int _tagSize = AesGcm.TagByteSizes.MaxSize;

    private readonly byte[] _key;

    /// <summary>Initializes a new instance of the <see cref="TokenProtector"/> class.</summary>
    /// <param name="keyPath">Key file. Created when it is missing or damaged.</param>
    public TokenProtector(string keyPath)
    {
        var key = File.Exists(keyPath) ? File.ReadAllBytes(keyPath) : [];
        if (key.Length != KeySize)
        {
            key = RandomNumberGenerator.GetBytes(KeySize);
            PrivateFile.Write(keyPath, stream => stream.Write(key));
        }

        _key = key;
    }

    /// <summary>Encrypts tokens for one user.</summary>
    /// <param name="userId">The user, without whom the result cannot be decrypted.</param>
    /// <param name="tokens">Tokens.</param>
    /// <returns>The encrypted text.</returns>
    public string Protect(Guid userId, TokenPair tokens)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(tokens);
        var data = new byte[_nonceSize + _tagSize + plain.Length];
        var nonce = data.AsSpan(0, _nonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, _tagSize);
        aes.Encrypt(nonce, plain, data.AsSpan(_nonceSize + _tagSize), data.AsSpan(_nonceSize, _tagSize), userId.ToByteArray());
        return Prefix + Convert.ToBase64String(data);
    }

    /// <summary>Decrypts tokens.</summary>
    /// <param name="userId">The user they were encrypted for.</param>
    /// <param name="text">The encrypted text.</param>
    /// <returns>The tokens, or null when the key is different or the text was changed.</returns>
    public TokenPair? Unprotect(Guid userId, string text)
    {
        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var data = Convert.FromBase64String(text[Prefix.Length..]);
            if (data.Length < _nonceSize + _tagSize)
            {
                return null;
            }

            var plain = new byte[data.Length - _nonceSize - _tagSize];
            using var aes = new AesGcm(_key, _tagSize);
            aes.Decrypt(
                data.AsSpan(0, _nonceSize),
                data.AsSpan(_nonceSize + _tagSize),
                data.AsSpan(_nonceSize, _tagSize),
                plain,
                userId.ToByteArray());
            return JsonSerializer.Deserialize<TokenPair>(plain);
        }
        catch (Exception e) when (e is FormatException or CryptographicException or JsonException)
        {
            return null;
        }
    }
}
