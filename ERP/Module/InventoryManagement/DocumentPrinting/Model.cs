using System.ComponentModel.DataAnnotations;

namespace KamnttraApi.Modules.Inventory.DocumentPrinting;

public class DocumentPrintJobResponse
{
    public int       Id           { get; set; }
    public string    DocumentType { get; set; } = null!;
    public int       DocumentId   { get; set; }
    public string?   DocNumber    { get; set; }
    public int       Copies       { get; set; }
    public string?   PrinterName  { get; set; }
    public string?   LayoutName   { get; set; }
    public string    Status       { get; set; } = null!;
    public string?   RequestedBy  { get; set; }
    public DateTime? PrintedAt    { get; set; }
    public string?   Remarks      { get; set; }
    public DateTime  CreatedAt    { get; set; }
    public DateTime? UpdatedAt    { get; set; }
}

public class DocumentPrintJobCreateRequest
{
    [Required, StringLength(50)]  public string  DocumentType { get; set; } = null!;
    [Range(1, int.MaxValue)]      public int     DocumentId   { get; set; }
    [StringLength(50)]            public string? DocNumber    { get; set; }
    [Range(1, 99)]                public int     Copies       { get; set; } = 1;
    [StringLength(100)]           public string? PrinterName  { get; set; }
    [StringLength(100)]           public string? LayoutName   { get; set; }
    [StringLength(500)]           public string? Remarks      { get; set; }
}

// The document itself can't be changed on a job; ask for a new job instead.
public class DocumentPrintJobUpdateRequest
{
    [Range(1, 99)]                public int     Copies      { get; set; } = 1;
    [StringLength(100)]           public string? PrinterName { get; set; }
    [StringLength(100)]           public string? LayoutName  { get; set; }
    [Required, StringLength(10)]  public string  Status      { get; set; } = "Queued";
    [StringLength(500)]           public string? Remarks     { get; set; }
}
