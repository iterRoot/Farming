using KamnttraApi.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KamnttraApi.Modules.PurchaseAP.LandedCostType;

// Landed Costs setup (Administration › Set Up › Purchasing › Landed Costs), as in SAP Business One:
// each cost type a Landed Cost document can carry (Freight, Insurance, Customs Duty...), with
//   • AllocationBy      — how its amount is split over the receipt lines by default
//                         (cash value, quantity, weight, volume or equally);
//   • AllocationAccount — the G/L account that clears it between the landed cost document
//                         (credit) and the broker's A/P service invoice (debit). Empty falls back
//                         to Inventory Offset (GR/IR clearing) from GL Account Determination.
// LandedCostLine.CostType stores the type's Name.
public class LandedCostType : AuditableEntity
{
    public string? Code              { get; set; }
    public string  Name              { get; set; } = null!;   // e.g. "Freight" — matches LandedCostLine.CostType
    public string  AllocationBy      { get; set; } = LandedCostAllocation.CashValue;
    public string? AllocationAccount { get; set; }
    public string? Remarks           { get; set; }
    public bool    Active            { get; set; } = true;
}

/// <summary>The ways a landed cost can be split over the receipt lines.</summary>
public static class LandedCostAllocation
{
    public const string CashValue = "CashValue";               // SAP "Cash Value Before Customs"
    public const string CashValueAfterCustoms = "CashValueAfterCustoms";
    public const string Quantity  = "Quantity";
    public const string Weight    = "Weight";
    public const string Volume    = "Volume";
    public const string Equal     = "Equal";

    public static readonly string[] All = { CashValue, CashValueAfterCustoms, Quantity, Weight, Volume, Equal };

    /// <summary>The canonical spelling of a method, or null when it isn't one.</summary>
    public static string? Canonical(string? value)
    {
        var v = (value ?? "").Replace(" ", "");
        if (string.Equals(v, "CashValueBeforeCustoms", StringComparison.OrdinalIgnoreCase)) return CashValue;
        return All.FirstOrDefault(a => string.Equals(a, v, StringComparison.OrdinalIgnoreCase));
    }
}

public class LandedCostTypeConfig : IEntityTypeConfiguration<LandedCostType>
{
    public void Configure(EntityTypeBuilder<LandedCostType> b)
    {
        b.ToTable("KLCTYP");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(20);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.AllocationBy).HasMaxLength(30).IsRequired().HasDefaultValue(LandedCostAllocation.CashValue);
        b.Property(x => x.AllocationAccount).HasMaxLength(50);
        b.Property(x => x.Remarks).HasMaxLength(300);
        b.HasIndex(x => x.Name).IsUnique();
    }
}
