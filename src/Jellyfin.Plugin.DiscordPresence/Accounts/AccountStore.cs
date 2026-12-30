using System.Text.Json;
using System.Text.Json.Serialization;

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

/// <summary>Keeps accounts in a JSON file that only the server's own user can read.</summary>
public sealed class AccountStore : IAccountStore
{
    private static readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, LinkedAccount> _accounts;

    /// <summary>Initializes a new instance of the <see cref="AccountStore"/> class.</summary>
    /// <param name="path">File path.</param>
    public AccountStore(string path)
    {
        _path = path;
        _accounts = Load(path);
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

    private static Dictionary<Guid, LinkedAccount> Load(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<LinkedAccount>>(File.ReadAllText(path), _json)!
                .ToDictionary(a => a.UserId, a => a with { Settings = (a.Settings ?? new()).Normalize() });
        }
        catch (JsonException)
        {
            // Keep the damaged file for inspection instead of overwriting it on the next save.
            File.Move(path, path + ".corrupt", overwrite: true);
            return [];
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.Delete(temp);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(temp, options))
        {
            JsonSerializer.Serialize(stream, _accounts.Values, _json);
        }

        File.Move(temp, _path, overwrite: true);
    }
}
