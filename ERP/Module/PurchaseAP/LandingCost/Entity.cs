using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using KamnttraApi.Core;
using BPEntity = KamnttraApi.Modules.BusinessPartners.BusinessPartnersMaster.BusinessPartnersMaster;
using GoodsReceiptPOEntity = KamnttraApi.Modules.PurchaseAP.GoodsReceiptPO.GoodsReceiptPO;

namespace KamnttraApi.Modules.PurchaseAP.LandingCost;

// ══════════════════════════════════════════════════════════════════════════════
// HEADER — allocates a set of extra costs (freight, customs duty, insurance,
// handling...) billed by one broker across one or more Goods Receipt POs. Each
// cost line is split over the receipt lines by its own method (cash value,
// quantity, weight, volume or equally). Posting raises the moving-average
// ItemsMaster.ItemCost by the part that belongs to units still on hand, spread
// over everything on hand; the part for units already sold goes to Price Difference.
// ══════════════════════════════════════════════════════════════════════════════
public class LandedCost : AuditableEntity
{
    public string    DocNum      { get; set; } = "";
    public DateTime? PostingDate { get; set; }
    public DateTime? DocDate     { get; set; }
    public string    Status      { get; set; } = "D";   // D=Draft, O=Posted, C=Closed (a later landed cost corrected it)

    public DateTime? DueDate     { get; set; }           // due date of the broker's bill

    // The broker: who billed the landed costs (freight forwarder, carrier, customs agent). SAP calls the
    // goods supplier "Vendor" and this one "Broker"; the goods suppliers come from the receipts.
    public int       VendorId { get; set; }
    public BPEntity   Vendor  { get; set; } = null!;

    public decimal   Total   { get; set; }                // sum of CostLines, snapshot at Post
    public string?   Remarks { get; set; }

    public string?   Reference      { get; set; }         // any extra reference number
    public string?   FileNo         { get; set; }         // the broker's own number for this shipment / invoice
    public string?   BillOfLadingNo { get; set; }
    public string?   TransportType  { get; set; }         // Sea, Air, Land, Courier...
    public string?   JournalRemarks { get; set; }         // memo of the journal entry; default "Landed Costs — <DocNum>"

    // Set when posted: the journal entry (SAP "Trans. No.") and the broker's A/P Invoice.
    public int?      JournalEntryId { get; set; }
    public int?      ApInvoiceId    { get; set; }

    // Customs (SAP Items-tab footer). Each row's projected customs = (its FOB value + its share of the
    // costs marked Include for Customs) × its duty group's rate. ActualCustoms is the amount on the
    // customs bill (null → the projected total), spread over the rows in proportion to their projected
    // customs. CustomsAffectsInventory off sends customs to each duty group's customs expense account
    // instead of into item cost.
    public decimal?  ActualCustoms           { get; set; }
    public bool      CustomsAffectsInventory { get; set; } = true;
    public decimal   CustomsTotal            { get; set; }   // customs actually charged, snapshot at Post

    // Currency: cost lines and actual customs are entered in Currency; 1 Currency = ExchangeRate in local
    // currency (USD). Everything is allocated and posted in local currency.
    public string    Currency        { get; set; } = "USD";
    public decimal   ExchangeRate    { get; set; } = 1m;
    public decimal?  ActualCustomsFC { get; set; }   // actual customs as entered, in Currency

    // A landed cost based on an earlier posted one (its final amounts): posting it posts only the
    // difference, and closes the earlier one.
    public int?      BaseLandedCostId { get; set; }
    public int?      ApCreditNoteId   { get; set; }   // broker's credit memo when the correction lowers the costs

    // Price list updated with each item's warehouse price when it posts.
    public int?      PriceListId      { get; set; }

    public ICollection<LandedCostBaseDoc>    BaseDocs    { get; set; } = new List<LandedCostBaseDoc>();
    public ICollection<LandedCostLine>       CostLines   { get; set; } = new List<LandedCostLine>();
    public ICollection<LandedCostItem>       Items       { get; set; } = new List<LandedCostItem>();
    public ICollection<LandedCostAttachment> Attachments { get; set; } = new List<LandedCostAttachment>();
}

// ══════════════════════════════════════════════════════════════════════════════
// BASE DOCS — the Goods Receipt PO(s) this Landed Cost allocates across.
// ══════════════════════════════════════════════════════════════════════════════
public class LandedCostBaseDoc : AuditableEntity
{
    public int            LandedCostId { get; set; }
    public LandedCost     LandedCost   { get; set; } = null!;

    public int                 GoodsReceiptPOId { get; set; }
    public GoodsReceiptPOEntity GoodsReceiptPO  { get; set; } = null!;
}

// ══════════════════════════════════════════════════════════════════════════════
// COST LINES — the individual extra charges being allocated (Freight $500,
// Customs Duty $120...).
// ══════════════════════════════════════════════════════════════════════════════
public class LandedCostLine : AuditableEntity
{
    public int         LandedCostId { get; set; }
    public LandedCost  LandedCost   { get; set; } = null!;

    public string  CostType     { get; set; } = "Freight";  // a LandedCostType's Name
    public string  AllocationBy { get; set; } = LandedCostType.LandedCostAllocation.CashValue;  // defaults from the type
    public decimal Amount       { get; set; }   // local currency (USD)
    public decimal AmountFC     { get; set; }   // as entered, in the landed cost's currency
    public bool    IncludeForCustoms { get; set; }   // counted in the customs value (FOB + included costs)
    public string? Remarks      { get; set; }
}

// ══════════════════════════════════════════════════════════════════════════════
// ITEMS (SAP "Items" tab) — one row per stock line of the base receipts, kept so the
// document shows how its costs were split. Rebuilt from the receipts on every save and
// on Post; only Allocate (the "Expenditure" switch) is the user's own choice.
// ══════════════════════════════════════════════════════════════════════════════
public class LandedCostItem : AuditableEntity
{
    public int         LandedCostId { get; set; }
    public LandedCost  LandedCost   { get; set; } = null!;

    public int     GoodsReceiptPOId     { get; set; }
    public int     GoodsReceiptPOLineId { get; set; }
    public int     ItemId               { get; set; }
    public string  ItemCode             { get; set; } = "";
    public string? ItemName             { get; set; }
    public string? WhsCode              { get; set; }

    public decimal Quantity      { get; set; }
    public decimal BasePrice     { get; set; }   // net unit price on the receipt, after line discount (FOB)
    public decimal BaseValue     { get; set; }   // net line value on the receipt
    public decimal Weight        { get; set; }   // quantity × the item's purchase weight
    public decimal Volume        { get; set; }   // quantity × the item's purchase volume
    public bool    Allocate      { get; set; } = true;

    public decimal AllocatedCost { get; set; }   // landed costs put on this row
    public decimal Expenditure   { get; set; }   // AllocatedCost ÷ Quantity
    public decimal WhsPrice      { get; set; }   // BasePrice + Expenditure (+ customs per unit when customs affect inventory)
    // Customs: the item's duty group and rate (the rate can be changed per row), the FOB value plus its
    // share of the costs included for customs, projected customs, and the customs actually charged.
    public string? CustomsGroup     { get; set; }
    public decimal CustomsRate      { get; set; }
    public bool    CustomsRateSet   { get; set; }   // the rate was typed on this row, not taken from the group
    public decimal FobAndIncluded   { get; set; }
    public decimal ProjectedCustoms { get; set; }
    public decimal CustomsValue     { get; set; }
    public string? ReleaseNo        { get; set; }   // customs release number

    // Filled at Post: how much of the row's cost went to stock still on hand, how much to
    // Price Difference for units already sold, and the item's cost afterwards.
    public decimal InventoryValue { get; set; }
    public decimal ExpensedValue  { get; set; }
    public decimal NewItemCost    { get; set; }
}

// ══════════════════════════════════════════════════════════════════════════════
// ATTACHMENTS (SAP "Attachments" tab) — bytes kept in database storage, as on AR Invoice.
// ══════════════════════════════════════════════════════════════════════════════
public class LandedCostAttachment : AuditableEntity
{
    public int        LandedCostId { get; set; }
    public LandedCost LandedCost   { get; set; } = null!;

    public string   FileName     { get; set; } = "";
    public string   FilePath     { get; set; } = "";   // storage key
    public long     FileSize     { get; set; }
    public string?  ContentType  { get; set; }
    public DateTime UploadedDate { get; set; }
}

// ─── EF CONFIG ─────────────────────────────────────────────────────────────
public class LandedCostConfig : IEntityTypeConfiguration<LandedCost>
{
    public void Configure(EntityTypeBuilder<LandedCost> b)
    {
        b.ToTable("KLDC");
        b.HasKey(x => x.Id);

        b.Property(x => x.DocNum).HasMaxLength(100).IsRequired();
        b.Property(x => x.Status).HasMaxLength(5).IsRequired();
        b.Property(x => x.Total).HasPrecision(18, 2);
        b.Property(x => x.Remarks).HasMaxLength(500);
        b.Property(x => x.Reference).HasMaxLength(100);
        b.Property(x => x.FileNo).HasMaxLength(100);
        b.Property(x => x.BillOfLadingNo).HasMaxLength(100);
        b.Property(x => x.TransportType).HasMaxLength(50);
        b.Property(x => x.JournalRemarks).HasMaxLength(254);
        b.Property(x => x.ActualCustoms).HasPrecision(18, 2);
        b.Property(x => x.CustomsTotal).HasPrecision(18, 2);
        b.Property(x => x.CustomsAffectsInventory).HasDefaultValue(true);
        b.Property(x => x.Currency).HasMaxLength(10).IsRequired().HasDefaultValue("USD");
        b.Property(x => x.ExchangeRate).HasPrecision(18, 6).HasDefaultValue(1m);
        b.Property(x => x.ActualCustomsFC).HasPrecision(18, 2);
        b.HasIndex(x => x.BaseLandedCostId);

        b.HasOne(x => x.Vendor)
         .WithMany()
         .HasForeignKey(x => x.VendorId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.BaseDocs)
         .WithOne(x => x.LandedCost)
         .HasForeignKey(x => x.LandedCostId)
         .OnDelete(DeleteBehavior.Cascade);

        b.HasMany(x => x.CostLines)
         .WithOne(x => x.LandedCost)
         .HasForeignKey(x => x.LandedCostId)
         .OnDelete(DeleteBehavior.Cascade);

        b.HasMany(x => x.Items)
         .WithOne(x => x.LandedCost)
         .HasForeignKey(x => x.LandedCostId)
         .OnDelete(DeleteBehavior.Cascade);

        b.HasMany(x => x.Attachments)
         .WithOne(x => x.LandedCost)
         .HasForeignKey(x => x.LandedCostId)
         .OnDelete(DeleteBehavior.Cascade);

        b.HasCheckConstraint("CK_LandedCost_Status", "\"Status\" IN ('D','O','C')");
    }
}

public class LandedCostBaseDocConfig : IEntityTypeConfiguration<LandedCostBaseDoc>
{
    public void Configure(EntityTypeBuilder<LandedCostBaseDoc> b)
    {
        b.ToTable("LDC1");
        b.HasKey(x => x.Id);

        b.HasOne(x => x.GoodsReceiptPO)
         .WithMany()
         .HasForeignKey(x => x.GoodsReceiptPOId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.LandedCostId, x.GoodsReceiptPOId }).IsUnique();
    }
}

public class LandedCostLineConfig : IEntityTypeConfiguration<LandedCostLine>
{
    public void Configure(EntityTypeBuilder<LandedCostLine> b)
    {
        b.ToTable("LDC2");
        b.HasKey(x => x.Id);

        b.Property(x => x.CostType).HasMaxLength(100).IsRequired();
        b.Property(x => x.AllocationBy).HasMaxLength(30).IsRequired().HasDefaultValue(LandedCostType.LandedCostAllocation.CashValue);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.AmountFC).HasPrecision(18, 2);
        b.Property(x => x.Remarks).HasMaxLength(500);
    }
}

public class LandedCostItemConfig : IEntityTypeConfiguration<LandedCostItem>
{
    public void Configure(EntityTypeBuilder<LandedCostItem> b)
    {
        b.ToTable("LDC3");
        b.HasKey(x => x.Id);
        b.Property(x => x.ItemCode).HasMaxLength(50).IsRequired();
        b.Property(x => x.ItemName).HasMaxLength(200);
        b.Property(x => x.WhsCode).HasMaxLength(50);
        b.Property(x => x.CustomsGroup).HasMaxLength(50);
        b.Property(x => x.ReleaseNo).HasMaxLength(50);
        b.Property(x => x.CustomsRate).HasPrecision(9, 4);
        foreach (var p in new[] { nameof(LandedCostItem.FobAndIncluded), nameof(LandedCostItem.ProjectedCustoms), nameof(LandedCostItem.CustomsValue) })
            b.Property(p).HasPrecision(18, 2);
        foreach (var p in new[] { nameof(LandedCostItem.Quantity), nameof(LandedCostItem.Weight), nameof(LandedCostItem.Volume) })
            b.Property(p).HasPrecision(18, 4);
        foreach (var p in new[] { nameof(LandedCostItem.BasePrice), nameof(LandedCostItem.Expenditure), nameof(LandedCostItem.WhsPrice), nameof(LandedCostItem.NewItemCost) })
            b.Property(p).HasPrecision(18, 6);
        foreach (var p in new[] { nameof(LandedCostItem.BaseValue), nameof(LandedCostItem.AllocatedCost), nameof(LandedCostItem.InventoryValue), nameof(LandedCostItem.ExpensedValue) })
            b.Property(p).HasPrecision(18, 2);
        b.HasIndex(x => x.LandedCostId);
    }
}

public class LandedCostAttachmentConfig : IEntityTypeConfiguration<LandedCostAttachment>
{
    public void Configure(EntityTypeBuilder<LandedCostAttachment> b)
    {
        b.ToTable("LDC4");
        b.HasKey(x => x.Id);
        b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
        b.Property(x => x.FilePath).HasMaxLength(500).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(150);
    }
}
