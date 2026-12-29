namespace KamnttraApi.Modules.PurchaseAP.LandedCostType;

public class LandedCostTypeDto
{
    public int     Id                    { get; set; }
    public string? Code                  { get; set; }
    public string  Name                  { get; set; } = null!;
    public string  AllocationBy          { get; set; } = LandedCostAllocation.CashValue;
    public string? AllocationAccount     { get; set; }
    public string? AllocationAccountName { get; set; }
    public string? Remarks               { get; set; }
    public bool    Active                { get; set; } = true;
}
