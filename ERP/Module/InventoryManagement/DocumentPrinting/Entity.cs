using KamnttraApi.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KamnttraApi.Modules.Inventory.DocumentPrinting;

// ═══════════════════════════════════════════════════════════════
// DOCUMENT PRINT JOB  (KDPJ)
// SAP B1 equivalent: Document Printing
// One row per request to print a document (delivery note, goods issue, pick list…): which document, how many
// copies, on which printer and layout, and how it ended. Together the rows are the print history of a document.
//
// Status:  Queued → Printed | Failed | Cancelled      Failed → Queued | Cancelled
//          Printed and Cancelled are final.
// ═══════════════════════════════════════════════════════════════
public class DocumentPrintJob : AuditableEntity
{
    public string    DocumentType { get; set; } = null!;   // Delivery / GoodsIssue / PickList …
    public int       DocumentId   { get; set; }
    public string?   DocNumber    { get; set; }            // as shown to people, e.g. "DL-000123"
    public int       Copies       { get; set; } = 1;
    public string?   PrinterName  { get; set; }
    public string?   LayoutName   { get; set; }
    public string    Status       { get; set; } = "Queued";
    public string?   RequestedBy  { get; set; }            // user id that asked, set from the sign-in
    public DateTime? PrintedAt    { get; set; }
    public string?   Remarks      { get; set; }
}

public class DocumentPrintJobConfig : IEntityTypeConfiguration<DocumentPrintJob>
{
    public void Configure(EntityTypeBuilder<DocumentPrintJob> b)
    {
        b.ToTable("KDPJ");
        b.HasKey(x => x.Id);

        b.Property(x => x.DocumentType).HasMaxLength(50).IsRequired();
        b.Property(x => x.DocNumber).HasMaxLength(50);
        b.Property(x => x.PrinterName).HasMaxLength(100);
        b.Property(x => x.LayoutName).HasMaxLength(100);
        b.Property(x => x.Status).HasMaxLength(10).IsRequired();
        b.Property(x => x.RequestedBy).HasMaxLength(100);
        b.Property(x => x.Remarks).HasMaxLength(500);

        b.HasIndex(x => new { x.DocumentType, x.DocumentId });
    }
}
