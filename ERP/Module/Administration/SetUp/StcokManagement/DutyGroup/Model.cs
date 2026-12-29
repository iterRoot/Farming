// ═══════════════════════════════════════════════════════════════
// Model.cs
// ═══════════════════════════════════════════════════════════════
namespace KamnttraApi.Modules.Inventory.DutyGroups;

public class DutyGroupResponse
{
    public int      Id          { get; set; }
    public string   Code        { get; set; } = null!;
    public string   Name        { get; set; } = null!;
    public decimal  DutyRate    { get; set; }
    public string?  Description { get; set; }
    public string?  HsCode      { get; set; }
    public bool     IsActive    { get; set; }
    public string?  Remarks     { get; set; }
    public string?  CustomsAllocationAccount     { get; set; }
    public string?  CustomsAllocationAccountName { get; set; }
    public string?  CustomsExpenseAccount        { get; set; }
    public string?  CustomsExpenseAccountName    { get; set; }
    public DateTime CreatedAt   { get; set; }
    public DateTime UpdatedAt   { get; set; }
}

public class DutyGroupRequest
{
    public string   Code        { get; set; } = null!;
    public string   Name        { get; set; } = null!;
    public decimal  DutyRate    { get; set; }
    public string?  Description { get; set; }
    public string?  HsCode      { get; set; }
    public bool     IsActive    { get; set; } = true;
    public string?  Remarks     { get; set; }
    public string?  CustomsAllocationAccount { get; set; }
    public string?  CustomsExpenseAccount    { get; set; }
}
