using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using KamnttraApi.Core;
using UserEntity = KamnttraApi.Modules.Administration.SetUp.User.User;
using UserGroupEntity = KamnttraApi.Modules.Administration.SetUp.UserGroup.UserGroup;

namespace KamnttraApi.Modules.Administration.Authorisations;

// ═══════════════════════════════════════════════════════════════
// AUTHORISATIONS  (route: /UserAuthorization)
// GET    /UserAuthorization           → every user + authorisation summary
// GET    /UserAuthorization/{userId}  → one user's permission tree
// PUT    /UserAuthorization/{userId}  → save it (creates on first save)
// POST   /UserAuthorization/{userId}/GrantFull → shortcut to full access
// DELETE /UserAuthorization/{userId}  → reset to nothing
// ═══════════════════════════════════════════════════════════════
public class UserAuthorizationController : MyController
{
    private readonly IUserAuthorizationRepository _repository;
    private readonly MyDbContext _db;
    private readonly SecurityAudit _audit;

    public UserAuthorizationController(IUserAuthorizationRepository repository, MyDbContext db, SecurityAudit audit)
    {
        _audit = audit;
        _repository = repository;
        _db = db;
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static Dictionary<string, string> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonOpts) ?? new(); }
        catch { return new(); }
    }

    private IActionResult Refused(string action, UserEntity target, string message)
    {
        _audit.ChangeRefused(action, target.UserId, "caller lacks the rights involved");
        return StatusCode(403, new { message });
    }

    // ── GET /UserAuthorization ─────────────────────────────────
    [HttpGet]
    public IActionResult GetAll()
    {
        var users  = _db.Set<UserEntity>().ToList();
        var groups = _db.Set<UserGroupEntity>().ToDictionary(g => g.Id, g => g.GroupName);
        var auths  = _repository.GetAll().ToDictionary(a => a.UserId);

        var rows = users.Select(u =>
        {
            auths.TryGetValue(u.Id, out var a);
            var perms = a == null ? new() : Parse(a.Permissions);

            return new AuthorizationListResponse
            {
                UserId            = u.Id,
                UserCode          = u.UserId,
                UserName          = u.UserName,
                Email             = u.Email,
                GroupName         = groups.TryGetValue(u.UserGroupId, out var gn) ? gn : null,
                Configured        = a != null,
                FullAuthorization = a?.FullAuthorization ?? false,
                FullCount         = perms.Count(p => p.Value == "Full"),
                ReadCount         = perms.Count(p => p.Value == "Read"),
                NoneCount         = perms.Count(p => p.Value == "None"),
                UpdatedAt         = a?.UpdatedAt ?? a?.CreatedAt,
            };
        }).OrderBy(r => r.UserName).ToList();

        return Ok(rows);
    }

    // ── GET /UserAuthorization/{userId} ────────────────────────
    [HttpGet("{userId:int}")]
    public IActionResult Get(int userId)
    {
        var user = _db.Set<UserEntity>().FirstOrDefault(u => u.Id == userId);
        if (user == null) return NotFound($"User not found: {userId}");

        var a = _repository.GetSingle(x => x.UserId == userId);
        return Ok(new AuthorizationDetailResponse
        {
            UserId            = user.Id,
            UserCode          = user.UserId,
            UserName          = user.UserName,
            Configured        = a != null,
            FullAuthorization = a?.FullAuthorization ?? false,
            Permissions       = a == null ? new() : Parse(a.Permissions),
        });
    }

    // ── PUT /UserAuthorization/{userId} ────────────────────────
    [HttpPut("{userId:int}")]
    public IActionResult Save(int userId, [FromBody] AuthorizationSaveRequest request)
    {
        var user = _db.Set<UserEntity>().FirstOrDefault(u => u.Id == userId);
        if (user == null) return NotFound($"User not found: {userId}");
        if (request == null) return BadRequest("No authorisation data supplied.");

        // The target must not hold rights the caller lacks, and the caller can't hand out more than they hold.
        if (!AccountGuard.CanManage(_db, User, user))
            return Refused("permissions.save", user, AccountGuard.Refusal);
        if (!AccountGuard.CanGrant(_db, User, request.FullAuthorization, request.Permissions))
            return Refused("permissions.save", user, AccountGuard.GrantRefusal);

        var perms = request.Permissions ?? new();
        // Full toggle forces every listed subject to Full for a consistent record
        if (request.FullAuthorization)
            foreach (var key in perms.Keys.ToList()) perms[key] = "Full";

        var json = JsonSerializer.Serialize(perms);

        var a = _repository.GetSingle(x => x.UserId == userId);
        var isNew = a == null;
        a ??= new UserAuthorization { UserId = userId, CreatedAt = DateTime.UtcNow, InActive = false };

        a.FullAuthorization = request.FullAuthorization;
        a.Permissions       = json;

        if (isNew) _repository.Add(a);
        else { a.UpdatedAt = DateTime.UtcNow; _repository.Update(a); }

        _repository.Commit();
        _audit.Changed("permissions.save", user.UserId, a.FullAuthorization
            ? "full authorisation"
            : $"{perms.Count(p => p.Value == "Full")} full, {perms.Count(p => p.Value == "Read")} read-only");
        return Ok(new { message = "Authorisations saved", userId, fullAuthorization = a.FullAuthorization });
    }

    // ── POST /UserAuthorization/{userId}/GrantFull ─────────────
    [HttpPost("{userId:int}/GrantFull")]
    public IActionResult GrantFull(int userId, [FromBody] AuthorizationSaveRequest? request)
    {
        var user = _db.Set<UserEntity>().FirstOrDefault(u => u.Id == userId);
        if (user == null) return NotFound($"User not found: {userId}");

        // Full authorisation is only the caller's to give if they have it themselves.
        if (!AccountGuard.CanGrant(_db, User, fullAuthorization: true, requested: null))
            return Refused("permissions.grant-full", user, AccountGuard.GrantRefusal);

        // Set every subject the caller knows about to Full (or {} if none sent)
        var perms = (request?.Permissions ?? new()).ToDictionary(p => p.Key, _ => "Full");
        var json  = JsonSerializer.Serialize(perms);

        var a = _repository.GetSingle(x => x.UserId == userId);
        var isNew = a == null;
        a ??= new UserAuthorization { UserId = userId, CreatedAt = DateTime.UtcNow, InActive = false };
        a.FullAuthorization = true;
        a.Permissions       = json;

        if (isNew) _repository.Add(a);
        else { a.UpdatedAt = DateTime.UtcNow; _repository.Update(a); }

        _repository.Commit();
        _audit.Changed("permissions.grant-full", user.UserId);
        return Ok(new { message = $"Full authorisation granted to {user.UserName}", userId });
    }

    // ── DELETE /UserAuthorization/{userId} ─────────────────────
    [HttpDelete("{userId:int}")]
    public IActionResult Delete(int userId)
    {
        var a = _repository.GetSingle(x => x.UserId == userId);
        if (a == null) return NotFound($"No authorisations for user {userId}");

        var target = _db.Set<UserEntity>().FirstOrDefault(u => u.Id == userId);
        if (target != null && !AccountGuard.CanManage(_db, User, target))
            return Refused("permissions.delete", target, AccountGuard.Refusal);

        _repository.Remove(a);
        _repository.Commit();
        var who = _db.Set<UserEntity>().Where(u => u.Id == userId).Select(u => u.UserId).FirstOrDefault() ?? $"#{userId}";
        _audit.Changed("permissions.delete", who, "record removed");
        return NoContent();
    }
}
