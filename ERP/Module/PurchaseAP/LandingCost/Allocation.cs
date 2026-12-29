using KamnttraApi.Modules.PurchaseAP.LandedCostType;

namespace KamnttraApi.Modules.PurchaseAP.LandingCost;

/// <summary>One receipt line as the allocation sees it.</summary>
public record AllocationRow(decimal Quantity, decimal BaseValue, decimal Weight, decimal Volume, bool Allocate);

/// <summary>One cost to split: its amount and how.</summary>
public record AllocationCost(string CostType, decimal Amount, string AllocationBy);

/// <summary>What one row receives.</summary>
public record AllocationResult(decimal AllocatedCost, decimal Expenditure);

// Splits each cost over the rows that take costs (Allocate), by that cost's own method:
//   CashValue → the row's net value on the receipt     Quantity → its quantity
//   Weight    → quantity × the item's purchase weight   Volume   → quantity × purchase volume
//   Equal     → the same share for every row
// Each cost is rounded to cents and the rounding remainder goes to the row with the largest
// basis, so the rows always add up to exactly the cost (SAP's "Amount to Balance" stays 0).
public static class LandedCostAllocator
{
    /// <summary>
    /// The rows' shares. A cost that can't be allocated (no row has a basis for its method) is
    /// left out and named in <c>Problems</c>, so a draft still shows the rest; Post refuses it.
    /// </summary>
    public static (List<AllocationResult> Results, List<string> Problems) Allocate(
        IReadOnlyList<AllocationRow> rows, IReadOnlyList<AllocationCost> costs)
    {
        var allocated = new decimal[rows.Count];
        var problems  = new List<string>();

        foreach (var cost in costs)
        {
            if (cost.Amount == 0) continue;
            var method = LandedCostAllocation.Canonical(cost.AllocationBy) ?? LandedCostAllocation.CashValue;

            var basis = rows.Select(r => r.Allocate ? Math.Max(0m, BasisOf(r, method)) : 0m).ToArray();
            var total = basis.Sum();
            if (total <= 0)
            {
                problems.Add(Nothing(cost.CostType, method));
                continue;
            }

            var shares = basis.Select(b => Math.Round(cost.Amount * b / total, 2)).ToArray();
            var largest = Array.IndexOf(basis, basis.Max());
            shares[largest] += cost.Amount - shares.Sum();

            for (var i = 0; i < rows.Count; i++) allocated[i] += shares[i];
        }

        var results = rows.Select((r, i) => new AllocationResult(
            allocated[i],
            r.Quantity > 0 ? Math.Round(allocated[i] / r.Quantity, 6) : 0m)).ToList();
        return (results, problems.Distinct().ToList());
    }

    /// <summary>Each cost's Factor: its amount as a percentage of the receipts' total net value.</summary>
    public static decimal Factor(decimal amount, decimal goodsValue) =>
        goodsValue > 0 ? Math.Round(amount * 100m / goodsValue, 2) : 0m;

    private static decimal BasisOf(AllocationRow r, string method) => method switch
    {
        LandedCostAllocation.Quantity => r.Quantity,
        LandedCostAllocation.Weight   => r.Weight,
        LandedCostAllocation.Volume   => r.Volume,
        LandedCostAllocation.Equal    => 1m,
        _                             => r.BaseValue,
    };

    private static string Nothing(string costType, string method) => method switch
    {
        LandedCostAllocation.Weight => $"{costType} is allocated by weight, but none of the items that take costs has a purchase weight. Set Purchase Weight in Item Master Data, or allocate it another way.",
        LandedCostAllocation.Volume => $"{costType} is allocated by volume, but none of the items that take costs has a purchase volume. Set Purchase Volume in Item Master Data, or allocate it another way.",
        _ => $"{costType} has nothing to be allocated to: switch on Expenditure for at least one item with a quantity and value.",
    };
}
