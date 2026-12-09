using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UserAuthEntity = KamnttraApi.Modules.Administration.Authorisations.UserAuthorization;
using UserEntity = KamnttraApi.Modules.Administration.SetUp.User.User;

namespace KamnttraApi.Core;

// Who may change whose account. Access to the Users screen (or to user import) isn't enough on its own:
// setting someone's password is as good as holding their rights, so the caller must already hold every
// right the target holds. Everyone may manage their own account.
public static class AccountGuard
{
    public const string Refusal = "You can't change this account: it has permissions that yours doesn't.";

    // Everything granted: the full-authorisation flag, or the seeded Manager without a record.
    public static bool IsUnrestricted(string? userId, UserAuthEntity? auth) =>
        auth is { FullAuthorization: true } || (auth == null && IsManager(userId));

    // Exactly "Manager": user IDs are case-sensitive, so "manager" is somebody else.
    private static bool IsManager(string? userId) =>
        string.Equals(userId, DefaultUserSeeder.ManagerUserId, StringComparison.Ordinal);

    public static bool CanManage(MyDbContext db, ClaimsPrincipal caller, UserEntity target)
    {
        if (CallerId(caller) is not { } callerId) return false;
        if (callerId == target.Id) return true;

        var mine = Record(db, callerId);
        if (IsUnrestricted(caller.FindFirst(ClaimTypes.Name)?.Value, mine)) return true;

        // Manager stays protected even with a limited record: it is the account of last resort.
        var theirs = Record(db, target.Id);
        if (IsManager(target.UserId) || theirs is { FullAuthorization: true }) return false;

        var held = Permissions(mine);
        return Permissions(theirs)
            .Where(p => SubjectMap.BySubject.ContainsKey(p.Key))   // only subjects the API actually enforces
            .All(p => Rank(held.GetValueOrDefault(p.Key)) >= Rank(p.Value));
    }

    public const string GrantRefusal = "You can't grant rights you don't hold yourself.";

    // Whether the caller may hand out these rights: full authorisation only if the caller is unrestricted, and
    // no subject above the level the caller holds. Without this, anyone allowed to edit Authorisations could
    // give themself (or anyone else) everything.
    public static bool CanGrant(MyDbContext db, ClaimsPrincipal caller, bool fullAuthorization, IDictionary<string, string>? requested)
    {
        if (CallerId(caller) is not { } callerId) return false;
        var mine = Record(db, callerId);
        if (IsUnrestricted(caller.FindFirst(ClaimTypes.Name)?.Value, mine)) return true;
        if (fullAuthorization) return false;

        var held = Permissions(mine);
        return (requested ?? new Dictionary<string, string>())
            .All(p => Rank(held.GetValueOrDefault(p.Key)) >= Rank(p.Value));
    }

    // Whether the caller holds everything (see IsUnrestricted). For features that cut across every subject,
    // such as a raw dump of any table, where no single subject's permission is the right one to check.
    public static bool IsCallerUnrestricted(MyDbContext db, ClaimsPrincipal caller) =>
        CallerId(caller) is { } id
        && IsUnrestricted(caller.FindFirst(ClaimTypes.Name)?.Value, Record(db, id));

    // Whether the caller holds Full on a subject.
    public static bool HasFull(MyDbContext db, ClaimsPrincipal caller, string subject)
    {
        if (CallerId(caller) is not { } callerId) return false;
        var mine = Record(db, callerId);
        return IsUnrestricted(caller.FindFirst(ClaimTypes.Name)?.Value, mine)
            || Permissions(mine).GetValueOrDefault(subject) == "Full";
    }

    private static int? CallerId(ClaimsPrincipal caller) =>
        int.TryParse(caller.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private static UserAuthEntity? Record(MyDbContext db, int userId) =>
        db.Set<UserAuthEntity>().AsNoTracking().FirstOrDefault(a => a.UserId == userId);

    // A record whose JSON can't be read grants nothing (rather than failing the request).
    private static Dictionary<string, string> Permissions(UserAuthEntity? auth)
    {
        if (string.IsNullOrWhiteSpace(auth?.Permissions)) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(auth.Permissions) ?? new(); }
        catch (JsonException) { return new(); }
    }

    private static int Rank(string? level) => level switch { "Full" => 2, "Read" => 1, _ => 0 };
}
