using KamnttraApi.Modules.PurchaseAP.LandedCostType;

namespace KamnttraApi.Modules.PurchaseAP.LandingCost;

/// <summary>One receipt line as the allocation sees it.</summary>
public record AllocationRow(decimal Quantity, decimal BaseValue, decimal Weight, decimal Volume, bool Allocate, decimal CustomsValue = 0);

/// <summary>One cost to split: its amount and how.</summary>
public record AllocationCost(string CostType, decimal Amount, string AllocationBy);

/// <summary>What one row receives.</summary>
public record AllocationResult(decimal AllocatedCost, decimal Expenditure);

// Splits each cost over the rows that take costs (Allocate), by that cost's own method:
//   CashValue → the row's net value on the receipt (SAP "Cash Value Before Customs")
//   CashValueAfterCustoms → that value plus the row's customs
//   Quantity  → its quantity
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
        LandedCostAllocation.CashValueAfterCustoms => r.BaseValue + r.CustomsValue,
        _                             => r.BaseValue,
    };

    private static string Nothing(string costType, string method) => method switch
    {
        LandedCostAllocation.Weight => $"{costType} is allocated by weight, but none of the items that take costs has a purchase weight. Set Purchase Weight in Item Master Data, or allocate it another way.",
        LandedCostAllocation.Volume => $"{costType} is allocated by volume, but none of the items that take costs has a purchase volume. Set Purchase Volume in Item Master Data, or allocate it another way.",
        _ => $"{costType} has nothing to be allocated to: switch on Expenditure for at least one item with a quantity and value.",
    };
}

/// <summary>One row as the customs calculation sees it: quantity, net value and duty rate (%).</summary>
public record CustomsRow(decimal Quantity, decimal BaseValue, decimal Rate);

/// <summary>A row's customs: FOB value plus its share of the included costs, projected and charged customs.</summary>
public record CustomsResult(decimal FobAndIncluded, decimal Projected, decimal Value);

// SAP's customs on a landed cost:
//   FOB and included costs = the row's net value + (costs included for customs ÷ total quantity) × its quantity
//   Projected customs      = FOB and included costs × the row's duty rate
//   Customs value          = the actual customs (the customs bill; defaults to the projected total) spread
//                            over the rows in proportion to their projected customs.
// Every split is rounded to cents with the remainder on the row with the largest basis, so the rows add up
// exactly.
public static class CustomsCalculator
{
    public static List<CustomsResult> Calculate(IReadOnlyList<CustomsRow> rows, decimal includedCosts, decimal? actualCustoms)
    {
        var n = rows.Count;
        if (n == 0) return new();

        var included = Split(includedCosts, rows.Select(r => Math.Max(0m, r.Quantity)).ToArray());
        var fob      = rows.Select((r, i) => r.BaseValue + included[i]).ToArray();
        var projected = rows.Select((r, i) => Math.Round(fob[i] * Math.Max(0m, r.Rate) / 100m, 2)).ToArray();
        var projectedTotal = projected.Sum();

        decimal[] value;
        var actual = actualCustoms ?? projectedTotal;
        if (actual == projectedTotal) value = projected;
        else if (projectedTotal > 0) value = Split(actual, projected);
        else if (fob.Sum() > 0) value = Split(actual, fob);
        else value = Split(actual, Enumerable.Repeat(1m, n).ToArray());

        return Enumerable.Range(0, n).Select(i => new CustomsResult(fob[i], projected[i], value[i])).ToList();
    }

    private static decimal[] Split(decimal amount, decimal[] basis)
    {
        var shares = new decimal[basis.Length];
        var total = basis.Sum();
        if (amount == 0 || total <= 0) return shares;
        for (var i = 0; i < basis.Length; i++) shares[i] = Math.Round(amount * basis[i] / total, 2);
        shares[Array.IndexOf(basis, basis.Max())] += amount - shares.Sum();
        return shares;
    }
}
