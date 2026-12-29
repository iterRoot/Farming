namespace KamnttraApi.Modules.PurchaseAP.LandingCost;

// ── Response ─────────────────────────────────────────────────────────────
public class LandedCostResponse
{
    public int       Id          { get; set; }
    public string    DocNum      { get; set; } = null!;
    public DateTime? PostingDate { get; set; }
    public DateTime? DocDate     { get; set; }
    public DateTime? DueDate     { get; set; }
    public string    Status      { get; set; } = null!;

    /// <summary>The broker (who billed the landed costs). Kept as VendorId for older callers.</summary>
    public int       VendorId    { get; set; }
    public string?   VendorName  { get; set; }
    public string?   VendorCode  { get; set; }

    public decimal   Total       { get; set; }
    public string?   Remarks     { get; set; }
    public string?   Reference      { get; set; }
    public string?   FileNo         { get; set; }
    public string?   BillOfLadingNo { get; set; }
    public string?   TransportType  { get; set; }
    public string?   JournalRemarks { get; set; }

    public int?      JournalEntryId { get; set; }
    public string?   JournalEntryNo { get; set; }
    public int?      ApInvoiceId    { get; set; }
    public string?   ApInvoiceDocNum { get; set; }

    public DateTime  CreatedAt   { get; set; }
    public DateTime? UpdatedAt   { get; set; }

    // Footer figures (SAP Items tab)
    public decimal   GoodsValue       { get; set; }   // receipts' net value of the rows
    public decimal   TotalFreight     { get; set; }   // sum of AllocatedCost over the rows
    public decimal   AmountToBalance  { get; set; }   // Total − TotalFreight; must be 0 to post
    public List<string> Problems      { get; set; } = new();   // what would stop it posting

    public List<LandedCostBaseDocResponse>    BaseDocs    { get; set; } = new();
    public List<LandedCostLineResponse>       CostLines   { get; set; } = new();
    public List<LandedCostItemResponse>       Items       { get; set; } = new();
    public List<LandedCostVendorResponse>     Vendors     { get; set; } = new();
    public List<LandedCostAttachmentResponse> Attachments { get; set; } = new();
}

public class LandedCostBaseDocResponse
{
    public int     Id               { get; set; }
    public int     GoodsReceiptPOId { get; set; }
    public string? DocNum           { get; set; }
    public decimal? Total           { get; set; }
    public string? VendorName       { get; set; }
}

public class LandedCostLineResponse
{
    public int     Id           { get; set; }
    public string  CostType     { get; set; } = null!;
    public string  AllocationBy { get; set; } = null!;
    public decimal Amount       { get; set; }
    public decimal Factor       { get; set; }   // % of the receipts' net value
    public string? Remarks      { get; set; }
}

public class LandedCostItemResponse
{
    public int     Id                   { get; set; }
    public int     GoodsReceiptPOId     { get; set; }
    public string? GoodsReceiptPODocNum { get; set; }
    public int     GoodsReceiptPOLineId { get; set; }
    public int     ItemId               { get; set; }
    public string  ItemCode             { get; set; } = "";
    public string? ItemName             { get; set; }
    public string? WhsCode              { get; set; }
    public decimal Quantity             { get; set; }
    public decimal BasePrice            { get; set; }
    public decimal BaseValue            { get; set; }
    public decimal Weight               { get; set; }
    public decimal Volume               { get; set; }
    public bool    Allocate             { get; set; }
    public decimal AllocatedCost        { get; set; }
    public decimal Expenditure          { get; set; }
    public decimal WhsPrice             { get; set; }
    public decimal Total                { get; set; }   // WhsPrice × Quantity
    public decimal InventoryValue       { get; set; }
    public decimal ExpensedValue        { get; set; }
    public decimal NewItemCost          { get; set; }
}

public class LandedCostVendorResponse
{
    public int     VendorId   { get; set; }
    public string? VendorCode { get; set; }
    public string? VendorName { get; set; }
}

public class LandedCostAttachmentResponse
{
    public int      Id           { get; set; }
    public string   FileName     { get; set; } = "";
    public long     FileSize     { get; set; }
    public string?  ContentType  { get; set; }
    public DateTime UploadedDate { get; set; }
}

/// <summary>A Goods Receipt PO as the Landed Cost screen lists it for Copy From.</summary>
public class LandedCostReceiptResponse
{
    public int       Id               { get; set; }
    public string    DocNum           { get; set; } = "";
    public DateTime? PostingDate      { get; set; }
    public string?   VendorName       { get; set; }
    public decimal   Total            { get; set; }
    public bool      LandedCostClosed { get; set; }
    public List<string> PostedLandedCosts { get; set; } = new();
}

// ── Request ──────────────────────────────────────────────────────────────
public class LandedCostRequest
{
    public DateTime?             PostingDate      { get; set; }
    public DateTime?             DocDate          { get; set; }
    public DateTime?             DueDate          { get; set; }
    /// <summary>The broker.</summary>
    public int                   VendorId         { get; set; }
    public string?               Remarks          { get; set; }
    public string?               Reference        { get; set; }
    public string?               FileNo           { get; set; }
    public string?               BillOfLadingNo   { get; set; }
    public string?               TransportType    { get; set; }
    public string?               JournalRemarks   { get; set; }
    public List<int>             GoodsReceiptPOIds { get; set; } = new();
    public List<LandedCostLineRequest> CostLines  { get; set; } = new();
    /// <summary>Receipt lines switched off for costs (Expenditure off), by Goods Receipt PO line id.</summary>
    public List<int>             ExcludedReceiptLineIds { get; set; } = new();
}

/// <summary>Body of POST /LandingCost/{id}/Post.</summary>
public class LandedCostPostRequest
{
    /// <summary>
    /// The service (non-stock) item the broker's bill is written with, such as "Delivery service".
    /// Posting creates an Open A/P Invoice to the broker with one line per cost line,
    /// so the amount becomes payable and can be paid with an Outgoing Payment.
    /// </summary>
    public int? BillItemId { get; set; }
}

public class LandedCostLineRequest
{
    public string  CostType     { get; set; } = "Freight";
    /// <summary>Empty takes the cost type's own Allocation By.</summary>
    public string? AllocationBy { get; set; }
    public decimal Amount       { get; set; }
    public string? Remarks      { get; set; }
}
