namespace KamnttraApi.Modules.PurchaseAP.GoodsReturn;

public class GoodsReturnRequest : KamnttraApi.Core.IHasBuyer
{
    public string?   BuyerCode   { get; set; }
    public string    DocNum      { get; set; } = "";
    public int       VendorId    { get; set; }
    public DateTime? PostingDate { get; set; }
    public string    Status      { get; set; } = "O";
    public decimal   Total       { get; set; }
    public string?   Remarks     { get; set; }

    public List<GoodsReturnLineRequest> Items { get; set; } = new();
}

public class GoodsReturnLineRequest
{
    /// <summary>Batch / serial numbers for this line — required when the item is managed by them.</summary>
    public List<KamnttraApi.Modules.InventoryManagement.InventoryJournal.BatchLine>? Batches { get; set; }

    public int     ItemId    { get; set; }
    /// <summary>Optional — falls back to the default warehouse when omitted.</summary>
    public string? WhsCode   { get; set; }
    public decimal Quantity  { get; set; }
    public decimal Price     { get; set; }
    public decimal Total     { get; set; }
    public int?    BaseEntry { get; set; }
    public string? BaseType  { get; set; }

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

public class GoodsReturnUpdateRequest : GoodsReturnRequest { }

public class GoodsReturnResponse
{
    public int       Id          { get; set; }
    public string    DocNum      { get; set; } = "";
    public DateTime? PostingDate { get; set; }
    public string    Status      { get; set; } = "O";
    public decimal   Total       { get; set; }
    public string?   Remarks     { get; set; }
    public string?   BuyerCode   { get; set; }
    public DateTime  CreatedAt   { get; set; }

    // Auto-created Journal Entry (reverse of Goods Receipt PO).
    public int?      JournalEntryId { get; set; }
    public string?   JournalNo      { get; set; }

    public int    VendorId   { get; set; }
    public string VendorCode { get; set; } = "";
    public string VendorName { get; set; } = "";

    public List<GoodsReturnLineResponse> Items { get; set; } = new();
}

public class GoodsReturnLineResponse
{
    public int     Id        { get; set; }
    public int     ItemId    { get; set; }
    public string  ItemCode  { get; set; } = "";
    public string? ItemName  { get; set; }
    public string? WhsCode   { get; set; }
    public decimal Quantity  { get; set; }
    public decimal Price     { get; set; }
    public decimal Total     { get; set; }
    public int?    BaseEntry { get; set; }
    public string? BaseType  { get; set; }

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