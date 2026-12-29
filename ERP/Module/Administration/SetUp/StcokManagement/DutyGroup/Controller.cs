// ═══════════════════════════════════════════════════════════════
// Controller.cs
// ═══════════════════════════════════════════════════════════════
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using ChartAccount = KamnttraApi.Modules.Financials.ChartOfAccounts.ChartOfAccounts;

namespace KamnttraApi.Modules.Inventory.DutyGroups;

[ApiController]
[Route("[controller]")]
public class DutyGroupController : ControllerBase
{
    private readonly IDutyGroupRepository _repository;
    private readonly IMapper              _mapper;
    private readonly MyDbContext          _db;

    public DutyGroupController(IDutyGroupRepository repository, IMapper mapper, MyDbContext db)
    {
        _repository = repository;
        _mapper     = mapper;
        _db         = db;
    }

    [HttpGet]
    public IActionResult GetAll()
    {
        var list = _repository.GetAll().OrderBy(x => x.DutyRate).ThenBy(x => x.Code).ToList();
        return Ok(list.Select(Respond).ToList());
    }

    [HttpGet("{id:int}")]
    public IActionResult GetById(int id)
    {
        var e = _repository.GetSingle(x => x.Id == id);
        if (e == null) return NotFound();
        return Ok(Respond(e));
    }

    [HttpPost]
    public IActionResult Create([FromBody] DutyGroupRequest dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var code = dto.Code.Trim().ToUpper();
        if (_repository.GetAll().Any(x => x.Code == code))
            return BadRequest($"Duty group code '{code}' already exists");
        var error = Validate(dto);
        if (error != null) return BadRequest(error);

        var entity       = _mapper.Map<DutyGroup>(dto);
        entity.Code      = code;
        Normalize(entity);
        entity.CreatedAt = DateTime.UtcNow;
        entity.InActive  = false;
        _repository.Add(entity);
        _repository.Commit();
        return Ok(Respond(entity));
    }

    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] DutyGroupRequest dto)
    {
        var entity = _repository.GetSingle(x => x.Id == id);
        if (entity == null) return NotFound();

        var code = dto.Code.Trim().ToUpper();
        if (_repository.GetAll().Any(x => x.Code == code && x.Id != id))
            return BadRequest($"Duty group code '{code}' already exists");
        var error = Validate(dto);
        if (error != null) return BadRequest(error);

        _mapper.Map(dto, entity);
        entity.Code      = code;
        Normalize(entity);
        entity.UpdatedAt = DateTime.UtcNow;
        _repository.Update(entity);
        _repository.Commit();
        return Ok(Respond(entity));
    }

    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
    {
        var entity = _repository.GetSingle(x => x.Id == id);
        if (entity == null) return NotFound();
        _repository.Remove(entity);
        _repository.Commit();
        return NoContent();
    }

    private string? Validate(DutyGroupRequest dto)
    {
        if (dto.DutyRate < 0 || dto.DutyRate > 1000) return "Duty rate must be between 0 and 1000 %.";
        foreach (var (label, code) in new[] { ("Customs allocation account", dto.CustomsAllocationAccount), ("Customs expense account", dto.CustomsExpenseAccount) })
        {
            if (string.IsNullOrWhiteSpace(code)) continue;
            var acct = _db.Set<ChartAccount>().FirstOrDefault(a => a.AcctCode == code.Trim());
            if (acct == null) return $"{label}: G/L account {code.Trim()} does not exist.";
            if (acct.IsGroup || !acct.AllowPosting) return $"{label}: G/L account {acct.AcctCode} ({acct.AcctName}) is a title account and can't take postings.";
            if (!acct.IsActive) return $"{label}: G/L account {acct.AcctCode} is inactive.";
        }
        return null;
    }

    private static void Normalize(DutyGroup e)
    {
        e.CustomsAllocationAccount = string.IsNullOrWhiteSpace(e.CustomsAllocationAccount) ? null : e.CustomsAllocationAccount.Trim();
        e.CustomsExpenseAccount    = string.IsNullOrWhiteSpace(e.CustomsExpenseAccount) ? null : e.CustomsExpenseAccount.Trim();
    }

    private DutyGroupResponse Respond(DutyGroup e)
    {
        var r = _mapper.Map<DutyGroupResponse>(e);
        var codes = new[] { e.CustomsAllocationAccount, e.CustomsExpenseAccount }.Where(c => c != null).ToList();
        if (codes.Count > 0)
        {
            var names = _db.Set<ChartAccount>().Where(a => codes.Contains(a.AcctCode)).ToDictionary(a => a.AcctCode, a => a.AcctName);
            r.CustomsAllocationAccountName = e.CustomsAllocationAccount != null ? names.GetValueOrDefault(e.CustomsAllocationAccount) : null;
            r.CustomsExpenseAccountName    = e.CustomsExpenseAccount != null ? names.GetValueOrDefault(e.CustomsExpenseAccount) : null;
        }
        return r;
    }
}
