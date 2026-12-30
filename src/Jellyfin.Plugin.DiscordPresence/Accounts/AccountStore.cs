using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.DiscordPresence.Configuration;
using Jellyfin.Plugin.DiscordPresence.Discord;

namespace Jellyfin.Plugin.DiscordPresence.Accounts;

/// <summary>Stores linked accounts.</summary>
public interface IAccountStore
{
    /// <summary>Gets every stored account.</summary>
    /// <returns>A snapshot.</returns>
    IReadOnlyList<LinkedAccount> GetAll();

    /// <summary>Gets a user's account, or an unlinked one with default settings.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <returns>The account.</returns>
    LinkedAccount Get(Guid userId);

    /// <summary>Changes an account and saves it.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="change">Change to apply.</param>
    /// <returns>The changed account.</returns>
    LinkedAccount Update(Guid userId, Func<LinkedAccount, LinkedAccount> change);
}

/// <summary>Keeps accounts in a JSON file, with encrypted tokens.</summary>
public sealed class AccountStore : IAccountStore
{
    private static readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly TokenProtector _protector;
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, LinkedAccount> _accounts;

    /// <summary>Initializes a new instance of the <see cref="AccountStore"/> class.</summary>
    /// <param name="path">File path.</param>
    /// <param name="protector">Encrypts the tokens.</param>
    public AccountStore(string path, TokenProtector protector)
    {
        _path = path;
        _protector = protector;
        _accounts = Load();
        if (_accounts.Count > 0)
        {
            // Version 1.0.0 stored tokens as plain text. Do not wait for the next change to replace them.
            Save();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<LinkedAccount> GetAll()
    {
        lock (_lock)
        {
            return [.. _accounts.Values];
        }
    }

    /// <inheritdoc />
    public LinkedAccount Get(Guid userId)
    {
        lock (_lock)
        {
            return _accounts.GetValueOrDefault(userId) ?? new LinkedAccount { UserId = userId };
        }
    }

    /// <inheritdoc />
    public LinkedAccount Update(Guid userId, Func<LinkedAccount, LinkedAccount> change)
    {
        lock (_lock)
        {
            var updated = change(Get(userId));
            _accounts[userId] = updated;
            Save();
            return updated;
        }
    }

    private Dictionary<Guid, LinkedAccount> Load()
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        List<StoredAccount> stored;
        try
        {
            stored = JsonSerializer.Deserialize<List<StoredAccount>>(File.ReadAllText(_path), _json)!;
        }
        catch (JsonException)
        {
            // Keep the damaged file for inspection instead of overwriting it on the next save.
            File.Move(_path, _path + ".corrupt", overwrite: true);
            return [];
        }

        return stored.ToDictionary(a => a.UserId, a => new LinkedAccount
        {
            UserId = a.UserId,
            Settings = (a.Settings ?? new()).Normalize(),
            ApplicationId = a.ApplicationId ?? string.Empty,
            Discord = a.Discord,
            Tokens = a.EncryptedTokens is { } text ? _protector.Unprotect(a.UserId, text) : a.Tokens,
        });
    }

    private void Save()
    {
        var stored = _accounts.Values.Select(a => new StoredAccount(
            a.UserId,
            a.Settings,
            a.ApplicationId,
            a.Discord,
            a.Tokens is { } tokens ? _protector.Protect(a.UserId, tokens) : null,
            null));
        PrivateFile.Write(_path, stream => JsonSerializer.Serialize(stream, stored, _json));
    }

    /// <summary>An account as it is written to the file.</summary>
    private sealed record StoredAccount(
        Guid UserId,
        UserSettings? Settings,
        string? ApplicationId,
        DiscordUser? Discord,
        string? EncryptedTokens,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TokenPair? Tokens);
}
