using System.ComponentModel.DataAnnotations;
using Jellyfin.Plugin.DiscordPresence.Accounts;
using Jellyfin.Plugin.DiscordPresence.Configuration;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Media;
using Jellyfin.Plugin.DiscordPresence.Presence;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.DiscordPresence.Api;

/// <summary>A library the user can hide.</summary>
/// <param name="Id">Library ID.</param>
/// <param name="Name">Library name.</param>
public sealed record LibraryInfo(Guid Id, string Name);

/// <summary>Everything the settings page shows.</summary>
/// <param name="UserName">Jellyfin user name.</param>
/// <param name="IsConfigured">Whether the administrator has set up a Discord application.</param>
/// <param name="DiscordName">Linked Discord name.</param>
/// <param name="IsLinked">Whether Discord access works.</param>
/// <param name="Pending">Sign-in in progress.</param>
/// <param name="Settings">Preferences.</param>
/// <param name="Libraries">Libraries visible to the user.</param>
public sealed record UserStatus(
    string UserName,
    bool IsConfigured,
    string? DiscordName,
    bool IsLinked,
    PendingLink? Pending,
    UserSettings Settings,
    IReadOnlyList<LibraryInfo> Libraries);

/// <summary>A linked user, as shown to administrators.</summary>
/// <param name="UserId">Jellyfin user ID.</param>
/// <param name="UserName">Jellyfin user name.</param>
/// <param name="DiscordName">Discord name.</param>
/// <param name="IsLinked">Whether Discord access works.</param>
public sealed record LinkedUserInfo(Guid UserId, string UserName, string? DiscordName, bool IsLinked);

/// <summary>Request for a preview.</summary>
public sealed record PreviewRequest
{
    /// <summary>Gets the unsaved settings.</summary>
    [Required]
    public UserSettings Settings { get; init; } = new();

    /// <summary>Gets the media kind.</summary>
    public MediaKind Kind { get; init; } = MediaKind.Movie;

    /// <summary>Gets a value indicating whether playback is paused.</summary>
    public bool Paused { get; init; }
}

/// <summary>API behind the settings pages.</summary>
[ApiController]
[Authorize]
[Route("DiscordPresence")]
public sealed class DiscordPresenceController : ControllerBase
{
    private const string UserIdClaim = "Jellyfin-UserId";
    private static readonly TimeSpan _testDuration = TimeSpan.FromSeconds(30);

    private readonly IAccountStore _accounts;
    private readonly LinkService _links;
    private readonly PresenceManager _presence;
    private readonly IUserManager _users;
    private readonly ILibraryManager _library;

    /// <summary>Initializes a new instance of the <see cref="DiscordPresenceController"/> class.</summary>
    /// <param name="accounts">Account store.</param>
    /// <param name="links">Link service.</param>
    /// <param name="presence">Presence manager.</param>
    /// <param name="users">User manager.</param>
    /// <param name="library">Library manager.</param>
    public DiscordPresenceController(
        IAccountStore accounts,
        LinkService links,
        PresenceManager presence,
        IUserManager users,
        ILibraryManager library)
    {
        _accounts = accounts;
        _links = links;
        _presence = presence;
        _users = users;
        _library = library;
    }

    private static PluginConfiguration Configuration => Plugin.Instance!.Configuration;

    /// <summary>Gets the settings page. It holds no data until it calls the API with the user's own token.</summary>
    /// <returns>The page.</returns>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetPage()
    {
        var type = typeof(Plugin);
        Response.Headers.ContentSecurityPolicy =
            "default-src 'none'; connect-src 'self'; img-src data:; style-src 'unsafe-inline'; script-src 'unsafe-inline'; "
            + "base-uri 'none'; form-action 'none'; frame-ancestors 'self'";
        Response.Headers.CacheControl = "no-cache";
        return File(type.Assembly.GetManifestResourceStream(type.Namespace + ".Web.user.html")!, "text/html; charset=utf-8");
    }

    /// <summary>Gets the script that adds a link to Jellyfin's user menu.</summary>
    /// <returns>The script.</returns>
    [HttpGet("menu.js")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetMenuScript()
    {
        var type = typeof(Plugin);
        Response.Headers.CacheControl = "public, max-age=86400";
        return File(type.Assembly.GetManifestResourceStream(type.Namespace + ".Web.menu.js")!, "text/javascript; charset=utf-8");
    }

    /// <summary>Gets the caller's status and settings.</summary>
    /// <returns>The status.</returns>
    [HttpGet("Me")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public ActionResult<UserStatus> GetStatus()
    {
        if (CallerId is not { } userId || _users.GetUserById(userId) is not { } user)
        {
            return Forbid();
        }

        var account = _accounts.Get(userId);
        var libraries = _library.GetVirtualFolders()
            .Select(f => Guid.TryParse(f.ItemId, out var id) ? _library.GetItemById<Folder>(id, user) : null)
            .OfType<Folder>()
            .Select(f => new LibraryInfo(f.Id, f.Name))
            .ToList();
        return new UserStatus(
            user.Username,
            Configuration.GetApplicationId() is not null,
            account.Discord?.Name,
            account.Tokens is not null,
            _links.GetPending(userId),
            account.Settings,
            libraries);
    }

    /// <summary>Saves the caller's settings.</summary>
    /// <param name="settings">Settings.</param>
    /// <returns>No content.</returns>
    [HttpPost("Me/Settings")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public ActionResult SaveSettings([FromBody, Required] UserSettings settings)
    {
        if (CallerId is not { } userId)
        {
            return Forbid();
        }

        _accounts.Update(userId, a => a with { Settings = settings.Normalize() });
        _presence.Refresh(userId);
        return NoContent();
    }

    /// <summary>Starts linking the caller's Discord account.</summary>
    /// <returns>The code to confirm on discord.com.</returns>
    [HttpPost("Me/Link")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<PendingLink>> Link()
    {
        if (CallerId is not { } userId)
        {
            return Forbid();
        }

        if (Configuration.GetApplicationId() is not { } applicationId)
        {
            return Conflict();
        }

        var pending = await _links.StartAsync(userId, applicationId, HttpContext.RequestAborted).ConfigureAwait(false);
        return pending is null ? StatusCode(StatusCodes.Status502BadGateway) : pending;
    }

    /// <summary>Unlinks the caller's Discord account.</summary>
    /// <returns>No content.</returns>
    [HttpPost("Me/Unlink")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> Unlink()
    {
        if (CallerId is not { } userId)
        {
            return Forbid();
        }

        await _presence.UnlinkAsync(userId).ConfigureAwait(false);
        return NoContent();
    }

    /// <summary>Renders sample media with unsaved settings.</summary>
    /// <param name="request">What to render.</param>
    /// <returns>The activity Discord would receive.</returns>
    [HttpPost("Me/Preview")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<Activity> Preview([FromBody, Required] PreviewRequest request) => BuildSample(request);

    /// <summary>Shows sample media on the caller's Discord profile for 30 seconds.</summary>
    /// <param name="request">What to show.</param>
    /// <returns>No content.</returns>
    [HttpPost("Me/Test")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult Test([FromBody, Required] PreviewRequest request)
    {
        if (CallerId is not { } userId)
        {
            return Forbid();
        }

        var account = _accounts.Get(userId);
        if (account.Tokens is null)
        {
            return Conflict();
        }

        _presence.ShowTest(userId, BuildSample(request) with { ApplicationId = account.ApplicationId }, _testDuration);
        return NoContent();
    }

    /// <summary>Lists users who linked Discord.</summary>
    /// <returns>The users.</returns>
    [HttpGet("Users")]
    [Authorize(Policy = "RequiresElevation")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IEnumerable<LinkedUserInfo>> GetUsers() =>
        _accounts.GetAll()
            .Where(a => a.Discord is not null || a.Tokens is not null)
            .Select(a => (Account: a, User: _users.GetUserById(a.UserId)))
            .Where(x => x.User is not null)
            .Select(x => new LinkedUserInfo(x.Account.UserId, x.User!.Username, x.Account.Discord?.Name, x.Account.Tokens is not null))
            .ToList();

    /// <summary>Unlinks another user.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <returns>No content.</returns>
    [HttpPost("Users/{userId}/Unlink")]
    [Authorize(Policy = "RequiresElevation")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> UnlinkUser([FromRoute] Guid userId)
    {
        await _presence.UnlinkAsync(userId).ConfigureAwait(false);
        return NoContent();
    }

    private static Activity BuildSample(PreviewRequest request) =>
        ActivityBuilder.Build(
            Samples.Get(request.Kind, request.Paused),
            request.Settings.Normalize(),
            Configuration.GetApplicationId() ?? string.Empty,
            Configuration.ActivityName,
            null);

    // API keys have no user, so they cannot act on "Me".
    private Guid? CallerId =>
        Guid.TryParse(User.FindFirst(UserIdClaim)?.Value, out var id) && id != Guid.Empty ? id : null;
}
