using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using KamnttraApi.Core;
using Account = KamnttraApi.Modules.Financials.ChartOfAccounts.ChartOfAccounts;

namespace KamnttraApi.Modules.PurchaseAP.LandedCostType;

// Landed Costs setup: the cost types, each with its default allocation method and allocation account.
public class LandedCostTypeController : MyController
{
    private readonly ILandedCostTypeRepository _repository;
    private readonly MyDbContext _db;

    public LandedCostTypeController(ILandedCostTypeRepository repository, MyDbContext db)
    {
        _repository = repository;
        _db = db;
    }

    private LandedCostTypeDto ToDto(LandedCostType e, Dictionary<string, string>? names = null) => new()
    {
        Id = e.Id, Code = e.Code, Name = e.Name, AllocationBy = e.AllocationBy,
        AllocationAccount = e.AllocationAccount,
        AllocationAccountName = e.AllocationAccount != null && names != null && names.TryGetValue(e.AllocationAccount, out var n) ? n : null,
        Remarks = e.Remarks, Active = e.Active,
    };

    private Dictionary<string, string> AccountNames(IEnumerable<string?> codes)
    {
        var list = codes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).Distinct().ToList();
        return _db.Set<Account>().Where(a => list.Contains(a.AcctCode)).ToDictionary(a => a.AcctCode, a => a.AcctName);
    }

    [HttpGet]
    public IActionResult Gets()
    {
        var rows = _repository.GetAll().OrderBy(x => x.Code ?? x.Name).ThenBy(x => x.Name).ToList();
        var names = AccountNames(rows.Select(r => r.AllocationAccount));
        return Ok(rows.Select(r => ToDto(r, names)));
    }

    [HttpGet("{id:int}")]
    public IActionResult Get(int id)
    {
        var item = _repository.GetSingle(x => x.Id == id);
        return item == null ? NotFound($"Item not found: {id}") : Ok(ToDto(item, AccountNames(new[] { item.AllocationAccount })));
    }

    [HttpPost]
    public IActionResult Insert([FromBody] LandedCostTypeDto dto)
    {
        var error = Validate(dto, null, out var clean);
        if (error != null) return BadRequest(error);

        var item = new LandedCostType { CreatedAt = DateTime.UtcNow };
        Apply(item, clean);
        _repository.Add(item);
        _repository.Commit();
        return Ok(ToDto(item, AccountNames(new[] { item.AllocationAccount })));
    }

    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] LandedCostTypeDto dto)
    {
        var item = _repository.GetSingle(x => x.Id == id);
        if (item == null) return NotFound($"Item not found: {id}");

        var error = Validate(dto, item, out var clean);
        if (error != null) return BadRequest(error);

        // Landed costs store the type by name: renaming a type that documents use would orphan them.
        if (clean.Name != item.Name && _db.Set<LandingCost.LandedCostLine>().Any(l => l.CostType == item.Name))
            return BadRequest($"'{item.Name}' is used on landed cost documents and can't be renamed. Make it inactive and add a new type instead.");

        Apply(item, clean);
        item.UpdatedAt = DateTime.UtcNow;
        _repository.Update(item);
        _repository.Commit();
        return Ok(ToDto(item, AccountNames(new[] { item.AllocationAccount })));
    }

    [HttpDelete]
    public IActionResult Delete(int id)
    {
        var item = _repository.GetSingle(x => x.Id == id);
        if (item == null) return NotFound($"Item not found: {id}");
        if (_db.Set<LandingCost.LandedCostLine>().Any(l => l.CostType == item.Name))
            return BadRequest($"'{item.Name}' is used on landed cost documents and can't be deleted. Make it inactive instead.");
        _repository.Remove(item);
        _repository.Commit();
        return NoContent();
    }

    private static void Apply(LandedCostType item, LandedCostTypeDto clean)
    {
        item.Code = clean.Code;
        item.Name = clean.Name;
        item.AllocationBy = clean.AllocationBy;
        item.AllocationAccount = clean.AllocationAccount;
        item.Remarks = clean.Remarks;
        item.Active = clean.Active;
    }

    private string? Validate(LandedCostTypeDto? dto, LandedCostType? current, out LandedCostTypeDto clean)
    {
        clean = new LandedCostTypeDto
        {
            Code = string.IsNullOrWhiteSpace(dto?.Code) ? null : dto!.Code!.Trim(),
            Name = (dto?.Name ?? "").Trim(),
            AllocationBy = LandedCostAllocation.Canonical(dto?.AllocationBy) ?? "",
            AllocationAccount = string.IsNullOrWhiteSpace(dto?.AllocationAccount) ? null : dto!.AllocationAccount!.Trim(),
            Remarks = dto?.Remarks?.Trim(),
            Active = dto?.Active ?? true,
        };
        var c = clean;

        if (c.Name.Length == 0) return "Name is required.";
        if (c.Name.Length > 100) return "Name can be at most 100 characters.";
        if (c.Code is { Length: > 20 }) return "Code can be at most 20 characters.";
        if (c.AllocationBy.Length == 0)
            return $"Allocation By must be one of: {string.Join(", ", LandedCostAllocation.All)}.";

        var id = current?.Id ?? 0;
        if (_repository.Existed(x => x.Name == c.Name && x.Id != id)) return $"'{c.Name}' already exists.";
        if (c.Code != null && _repository.Existed(x => x.Code == c.Code && x.Id != id)) return $"Code '{c.Code}' is already used.";

        if (c.AllocationAccount != null)
        {
            var acct = _db.Set<Account>().FirstOrDefault(a => a.AcctCode == c.AllocationAccount);
            if (acct == null) return $"G/L account {c.AllocationAccount} was not found in the chart of accounts.";
            if (acct.IsGroup || !acct.AllowPosting) return $"G/L account {c.AllocationAccount} ({acct.AcctName}) is a title account and can't take postings.";
            if (!acct.IsActive) return $"G/L account {c.AllocationAccount} ({acct.AcctName}) is inactive.";
        }
        return null;
    }
}
