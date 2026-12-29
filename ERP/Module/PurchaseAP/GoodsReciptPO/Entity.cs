using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using KamnttraApi.Core;
using KamnttraApi.Modules.Inventory.ItemsMaster;
using BPEntity = KamnttraApi.Modules.BusinessPartners.BusinessPartnersMaster.BusinessPartnersMaster;

namespace KamnttraApi.Modules.PurchaseAP.GoodsReceiptPO;

// HEADER
public class GoodsReceiptPO : AuditableEntity
{
    [System.ComponentModel.DataAnnotations.MaxLength(50)]
    public string? BuyerCode { get; set; }   // buyer (KSEB code)

    public string DocNum { get; set; } = "";
    public DateTime? PostingDate { get; set; }
    public DateTime? DocDate     { get; set; }
    public string Status { get; set; } = "O";
    public decimal Discount  { get; set; }
    public decimal Tax       { get; set; }
    public decimal TaxAmount { get; set; }
    public int VendorId { get; set; }
    public BPEntity Vendor { get; set; } = null!;
    public decimal Total { get; set; }
    public string? Remarks { get; set; }

    // Closed for landed costs (SAP "Close for Landed Costs"): set when a Landed Cost based on this
    // receipt is posted, so the same receipt isn't charged twice; reopened by hand when more costs arrive.
    public bool LandedCostClosed { get; set; }

    public ICollection<GoodsReceiptPOLine> Lines { get; set; } = new List<GoodsReceiptPOLine>();
}

// LINE
public class GoodsReceiptPOLine : AuditableEntity
{
    // Batch / serial numbers entered for this line — used when the document posts stock; not stored on the line.
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public List<KamnttraApi.Modules.InventoryManagement.InventoryJournal.BatchLine>? Batches { get; set; }

    public int LineNum { get; set; }

    public int GoodsReceiptPOId { get; set; }
    public GoodsReceiptPO GoodsReceiptPO { get; set; } = null!;

    public int ItemId { get; set; }
    public ItemsMaster Item { get; set; } = null!;

    public string? ItemCode { get; set; }
    public string? ItemName { get; set; }

    public decimal Quantity { get; set; }
    public decimal Price { get; set; }
    public decimal Total { get; set; }

    // 🔥 Base = Purchase Order
    public int? BaseEntry { get; set; }
    public int? BaseLine { get; set; }
    public string? BaseType { get; set; } // "PPO"

    // Line details from the document screen (kept so a reopened document shows what was entered)
    public string?  Branch      { get; set; }
    public decimal  Discount    { get; set; }   // %
    public decimal  DiscountSum { get; set; }
    public decimal  Vat         { get; set; }   // %
    public decimal  VatSum      { get; set; }
    public decimal  ItemCost    { get; set; }
    public decimal  GrossProfit { get; set; }
    public string?  UomName     { get; set; }
    public string?  UomCode     { get; set; }
    public string?  DocCurrency { get; set; }
    public string?  Dimension1  { get; set; }
    public string?  Dimension2  { get; set; }
    public string?  Dimension3  { get; set; }
    public string?  Dimension4  { get; set; }
    public string?  Dimension5  { get; set; }
    public string?  FreeText    { get; set; }
    public string?  Remark      { get; set; }
}

// CONFIG
public class GoodsReceiptPOConfig : IEntityTypeConfiguration<GoodsReceiptPO>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptPO> builder)
    {
        builder.ToTable("KPGR");
        builder.HasKey(x => x.Id);

        builder.HasIndex(x => x.DocNum).IsUnique();

        builder.Property(x => x.DocNum).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(1);
        builder.Property(x => x.Discount).HasPrecision(18, 2);
        builder.Property(x => x.Tax).HasPrecision(18, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.Remarks).HasMaxLength(1000);

        // Draft/Pending added alongside Open/Closed: a receipt can be saved
        // before it posts stock/GL, or parked awaiting approval — see
        // GoodsReceiptPOController's Draft/Post/Approve/Reject flow.
        builder.HasCheckConstraint("CK_GRPO_Status","\"Status\" IN ('O','C','D','P')");

        builder.Property(x => x.Total).HasPrecision(18, 2);

        builder.HasOne(x => x.Vendor)
               .WithMany()
               .HasForeignKey(x => x.VendorId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Lines)
               .WithOne(x => x.GoodsReceiptPO)
               .HasForeignKey(x => x.GoodsReceiptPOId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

public class GoodsReceiptPOLineConfig : IEntityTypeConfiguration<GoodsReceiptPOLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptPOLine> builder)
    {
        builder.ToTable("PGR1");
        builder.HasKey(x => x.Id);

        builder.HasIndex(x => new { x.GoodsReceiptPOId, x.LineNum }).IsUnique();

        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.Price).HasPrecision(18, 2);
        builder.Property(x => x.Total).HasPrecision(18, 2);

        builder.Property(m => m.Branch).HasMaxLength(50);
        builder.Property(m => m.Discount).HasPrecision(18, 4);
        builder.Property(m => m.DiscountSum).HasPrecision(18, 4);
        builder.Property(m => m.Vat).HasPrecision(18, 4);
        builder.Property(m => m.VatSum).HasPrecision(18, 4);
        builder.Property(m => m.ItemCost).HasPrecision(18, 4);
        builder.Property(m => m.GrossProfit).HasPrecision(18, 4);
        builder.Property(m => m.UomName).HasMaxLength(100);
        builder.Property(m => m.UomCode).HasMaxLength(50);
        builder.Property(m => m.DocCurrency).HasMaxLength(10);
        builder.Property(m => m.Dimension1).HasMaxLength(100);
        builder.Property(m => m.Dimension2).HasMaxLength(100);
        builder.Property(m => m.Dimension3).HasMaxLength(100);
        builder.Property(m => m.Dimension4).HasMaxLength(100);
        builder.Property(m => m.Dimension5).HasMaxLength(100);
        builder.Property(m => m.FreeText).HasMaxLength(254);
        builder.Property(m => m.Remark).HasMaxLength(500);
    }
}