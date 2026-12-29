using KamnttraApi.Modules.Financials.GLAccountDetermination;

namespace KamnttraApi.Modules.PurchaseAP.LandingCost;

/// <summary>
/// What a landed cost bills its broker, per account: each cost type's allocation account (Inventory
/// Offset when the type has none) and each duty group's customs allocation account. For a landed cost
/// based on an earlier one, only the difference from the earlier one's final amounts. Signed: a negative
/// amount is a cost that went down. The broker's A/P invoice debits these (or its credit memo credits
/// them), clearing what the landed cost's journal entry credited.
/// </summary>
public static class LandedCostBilling
{
    public sealed record Part(string Kind, string Label, string Account, decimal Amount);

    public static List<Part> Parts(MyDbContext db, GLAccountDetermination gl, int landedCostId)
    {
        var lc = db.Set<LandedCost>().FirstOrDefault(x => x.Id == landedCostId);
        if (lc == null) return new();
        var mine = Raw(db, landedCostId);
        var earlier = lc.BaseLandedCostId is int b ? Raw(db, b) : new();

        var keys = mine.Select(m => (m.Kind, m.Label)).Union(earlier.Select(e => (e.Kind, e.Label))).ToList();
        var labels = keys.Where(k => k.Kind == "Cost").Select(k => k.Label).Distinct().ToList();
        var typeAccounts = db.Set<LandedCostType.LandedCostType>().Where(t => labels.Contains(t.Name))
            .ToDictionary(t => t.Name, t => t.AllocationAccount);
        var groupCodes = keys.Where(k => k.Kind == "Customs").Select(k => k.Label).Distinct().ToList();
        var groupAccounts = db.Set<Inventory.DutyGroups.DutyGroup>().Where(d => groupCodes.Contains(d.Code))
            .ToDictionary(d => d.Code, d => d.CustomsAllocationAccount);

        var result = new List<Part>();
        foreach (var (kind, label) in keys)
        {
            var amount = mine.Where(m => m.Kind == kind && m.Label == label).Sum(m => m.Amount)
                       - earlier.Where(e => e.Kind == kind && e.Label == label).Sum(e => e.Amount);
            if (amount == 0) continue;
            var own = kind == "Cost" ? typeAccounts.GetValueOrDefault(label) : groupAccounts.GetValueOrDefault(label);
            var account = !string.IsNullOrWhiteSpace(own) ? own! : gl.InventoryOffset;
            if (string.IsNullOrWhiteSpace(account))
                throw new InvalidOperationException(kind == "Cost"
                    ? $"{label} has no allocation account and Inventory Offset (GR/IR clearing) is not set in GL Account Determination (KGLD)."
                    : $"Duty group '{label}' has no customs allocation account and Inventory Offset (GR/IR clearing) is not set in GL Account Determination (KGLD).");
            result.Add(new Part(kind, label, account!, amount));
        }
        return result;
    }

    /// <summary>As PurchaseAmounts for a journal entry, named as before.</summary>
    public static List<PurchaseAmount> Amounts(IEnumerable<Part> parts) =>
        parts.GroupBy(p => (p.Kind, p.Account))
             .Select(g => new PurchaseAmount(g.Key.Kind == "Cost" ? "Landed Costs Allocation" : "Customs Allocation", g.Key.Account, g.Sum(p => p.Amount)))
             .Where(a => a.Amount != 0)
             .ToList();

    // A landed cost's own final amounts: its cost lines by type, and its customs by duty group.
    private static List<(string Kind, string Label, decimal Amount)> Raw(MyDbContext db, int id)
    {
        var costs = db.Set<LandedCostLine>().Where(c => c.LandedCostId == id)
            .Select(c => new { c.CostType, c.Amount }).ToList()
            .Select(c => ("Cost", c.CostType, c.Amount));
        var customs = db.Set<LandedCostItem>().Where(i => i.LandedCostId == id && i.CustomsValue != 0)
            .Select(i => new { i.CustomsGroup, i.CustomsValue }).ToList()
            .Select(i => ("Customs", i.CustomsGroup ?? "", i.CustomsValue));
        return costs.Concat(customs).ToList();
    }
}
