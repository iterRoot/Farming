using KamnttraApi.Core;
using Microsoft.AspNetCore.Mvc;

namespace KamnttraApi.Modules.Administration.IntegrationServices;

// ═══════════════════════════════════════════════════════════════
// INTEGRATION SERVICE  (route: /IntegrationService)
// GET    /IntegrationService               → all (filter: serviceType, isActive, search)
// GET    /IntegrationService/Summary       → counters
// GET    /IntegrationService/{id}          → one
// POST   /IntegrationService               → create
// PUT    /IntegrationService/{id}          → update
// POST   /IntegrationService/{id}/Toggle   → switch active / inactive
// POST   /IntegrationService/{id}/SyncResult → record how the last sync went
// DELETE /IntegrationService/{id}          → delete
// The API never calls the stored address itself; it is a register the integrations (and people) read.
// ═══════════════════════════════════════════════════════════════
[ApiController]
[Route("[controller]")]
public class IntegrationServiceController : ControllerBase
{
    private static readonly string[] ServiceTypes = { "Webhook", "RestApi", "Sftp", "Email", "Database", "Other" };
    private static readonly string[] Directions   = { "Inbound", "Outbound", "Both" };
    private static readonly string[] AuthTypes    = { "None", "ApiKey", "Bearer", "Basic", "OAuth2" };
    private static readonly string[] SyncModes    = { "Manual", "Scheduled", "Realtime" };

    private readonly IIntegrationServiceRepository _repo;
    public IntegrationServiceController(IIntegrationServiceRepository repo) => _repo = repo;

    private static IntegrationServiceResponse ToResponse(IntegrationService x) => new()
    {
        Id = x.Id, Code = x.Code, Name = x.Name, Provider = x.Provider, ServiceType = x.ServiceType,
        Direction = x.Direction, EndpointUrl = x.EndpointUrl, AuthType = x.AuthType,
        CredentialSetting = x.CredentialSetting, SyncMode = x.SyncMode, SyncIntervalMinutes = x.SyncIntervalMinutes,
        LastSyncAt = x.LastSyncAt, LastSyncStatus = x.LastSyncStatus, LastSyncMessage = x.LastSyncMessage,
        IsActive = x.IsActive, Description = x.Description, Remarks = x.Remarks,
        CreatedAt = x.CreatedAt, UpdatedAt = x.UpdatedAt,
    };

    private static void Apply(IntegrationService e, IntegrationServiceRequest r)
    {
        e.Code                = r.Code.Trim().ToUpperInvariant();
        e.Name                = r.Name.Trim();
        e.Provider            = Clean(r.Provider);
        e.ServiceType         = r.ServiceType;
        e.Direction           = r.Direction;
        e.EndpointUrl         = Clean(r.EndpointUrl);
        e.AuthType            = r.AuthType;
        e.CredentialSetting   = Clean(r.CredentialSetting);
        e.SyncMode            = r.SyncMode;
        e.SyncIntervalMinutes = r.SyncMode == "Scheduled" ? r.SyncIntervalMinutes : null;
        e.IsActive            = r.IsActive;
        e.Description         = Clean(r.Description);
        e.Remarks             = Clean(r.Remarks);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Validate(IntegrationServiceRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Code)) return "Code is required.";
        if (string.IsNullOrWhiteSpace(r.Name)) return "Name is required.";
        if (!ServiceTypes.Contains(r.ServiceType)) return $"Service type must be one of: {string.Join(", ", ServiceTypes)}.";
        if (!Directions.Contains(r.Direction))     return $"Direction must be one of: {string.Join(", ", Directions)}.";
        if (!AuthTypes.Contains(r.AuthType))       return $"Authentication must be one of: {string.Join(", ", AuthTypes)}.";
        if (!SyncModes.Contains(r.SyncMode))       return $"Sync mode must be one of: {string.Join(", ", SyncModes)}.";

        if (!string.IsNullOrWhiteSpace(r.EndpointUrl))
        {
            if (!Uri.TryCreate(r.EndpointUrl.Trim(), UriKind.Absolute, out var u)
                || (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps))
                return "Endpoint URL must be a full http or https address.";
            if (!string.IsNullOrEmpty(u.UserInfo))
                return "Endpoint URL must not contain a user name or password; name the setting that holds the credential instead.";
        }

        if (r.SyncMode == "Scheduled" && r.SyncIntervalMinutes is null or < 1 or > 10080)
            return "A scheduled service needs a sync interval between 1 and 10080 minutes.";
        return null;
    }

    // ── GET /IntegrationService ────────────────────────────────
    [HttpGet]
    public IActionResult GetAll([FromQuery] string? serviceType = null, [FromQuery] bool? isActive = null, [FromQuery] string? search = null)
    {
        var q = _repo.GetAll();
        if (!string.IsNullOrWhiteSpace(serviceType)) q = q.Where(x => x.ServiceType == serviceType);
        if (isActive != null) q = q.Where(x => x.IsActive == isActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(x => x.Code.Contains(s.ToUpper()) || x.Name.Contains(s) || (x.Provider != null && x.Provider.Contains(s)));
        }
        return Ok(q.OrderBy(x => x.Code).ToList().Select(ToResponse).ToList());
    }

    // ── GET /IntegrationService/Summary ────────────────────────
    [HttpGet("Summary")]
    public IActionResult GetSummary()
    {
        var all = _repo.GetAll().ToList();
        var active = all.Where(x => x.IsActive).ToList();
        return Ok(new IntegrationServiceSummary
        {
            Total    = all.Count,
            Active   = active.Count,
            Failing  = active.Count(x => x.LastSyncStatus == "Failed"),
            NeverRun = active.Count(x => x.LastSyncAt == null),
        });
    }

    // ── GET /IntegrationService/{id} ───────────────────────────
    [HttpGet("{id:int}")]
    public IActionResult GetById(int id)
    {
        var e = _repo.GetSingle(x => x.Id == id);
        return e == null ? NotFound($"Integration service {id} not found") : Ok(ToResponse(e));
    }

    // ── POST /IntegrationService ───────────────────────────────
    [HttpPost]
    public IActionResult Create([FromBody] IntegrationServiceRequest dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var err = Validate(dto);
        if (err != null) return BadRequest(err);

        var code = dto.Code.Trim().ToUpperInvariant();
        if (_repo.GetAll().Any(x => x.Code == code))
            return BadRequest($"Integration service code '{code}' already exists");

        var e = new IntegrationService { CreatedAt = DateTime.UtcNow, InActive = false };
        Apply(e, dto);
        _repo.Add(e);
        _repo.Commit();
        return CreatedAtAction(nameof(GetById), new { id = e.Id }, ToResponse(e));
    }

    // ── PUT /IntegrationService/{id} ───────────────────────────
    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] IntegrationServiceRequest dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var e = _repo.GetSingle(x => x.Id == id);
        if (e == null) return NotFound($"Integration service {id} not found");
        var err = Validate(dto);
        if (err != null) return BadRequest(err);

        var code = dto.Code.Trim().ToUpperInvariant();
        if (_repo.GetAll().Any(x => x.Code == code && x.Id != id))
            return BadRequest($"Integration service code '{code}' already exists");

        Apply(e, dto);
        e.UpdatedAt = DateTime.UtcNow;
        _repo.Update(e);
        _repo.Commit();
        return Ok(ToResponse(e));
    }

    // ── POST /IntegrationService/{id}/Toggle ───────────────────
    [HttpPost("{id:int}/Toggle")]
    public IActionResult Toggle(int id)
    {
        var e = _repo.GetSingle(x => x.Id == id);
        if (e == null) return NotFound($"Integration service {id} not found");
        e.IsActive  = !e.IsActive;
        e.UpdatedAt = DateTime.UtcNow;
        _repo.Update(e);
        _repo.Commit();
        return Ok(new { isActive = e.IsActive });
    }

    // ── POST /IntegrationService/{id}/SyncResult ───────────────
    [HttpPost("{id:int}/SyncResult")]
    public IActionResult RecordSync(int id, [FromBody] SyncResultRequest dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var e = _repo.GetSingle(x => x.Id == id);
        if (e == null) return NotFound($"Integration service {id} not found");
        e.LastSyncAt      = DateTime.UtcNow;
        e.LastSyncStatus  = dto.Success ? "Success" : "Failed";
        e.LastSyncMessage = Clean(dto.Message);
        _repo.Update(e);
        _repo.Commit();
        return Ok(ToResponse(e));
    }

    // ── DELETE /IntegrationService/{id} ────────────────────────
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
    {
        var e = _repo.GetSingle(x => x.Id == id);
        if (e == null) return NotFound($"Integration service {id} not found");
        _repo.Remove(e);
        _repo.Commit();
        return NoContent();
    }
}
