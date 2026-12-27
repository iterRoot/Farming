
using KamnttraApi.Modules.Administration.DocumentNumberRange;
namespace KamnttraApi.Services;

// ═══════════════════════════════════════════════════════════════════
// Place this file at:  /ERP/Services/DocumentNumberService.cs
// Register in Program.cs:
//   builder.Services.AddScoped<IDocumentNumberService, DocumentNumberService>();
// ═══════════════════════════════════════════════════════════════════

public interface IDocumentNumberService
{
    string Next(string documentType, string? seriesName = null);
    string Peek(string documentType, string? seriesName = null);
}

public class DocumentNumberService : IDocumentNumberService
{
    private readonly MyDbContext _db;

    public DocumentNumberService(MyDbContext db) => _db = db;

    public string Next(string documentType, string? seriesName = null)
    {
        var range = GetRange(documentType, seriesName, persist: true);

        if (range == null)
            throw new InvalidOperationException(
                $"No number range configured for '{documentType}'. " +
                "Go to Administration → Document Numbering to create one.");

        // Atomic reserve: two concurrent callers can never be handed the same number.
        // It also enforces the locked / exhausted checks (see DocumentNumberRangeRepository.Reserve).
        int num = DocumentNumberRangeRepository.Reserve(_db, range);
        return Format(range, num);
    }

    public string Peek(string documentType, string? seriesName = null)
    {
        var range = GetRange(documentType, seriesName, persist: false);
        if (range == null) return $"{documentType}-NOT-CONFIGURED";
        return Format(range, range.NextNum);
    }

    private DocumentNumberRange? GetRange(string documentType, string? seriesName, bool persist)
    {
        var q = _db.Set<DocumentNumberRange>()
                   .Where(d => d.DocumentType == documentType && !d.IsLocked);
        return !string.IsNullOrEmpty(seriesName)
            ? q.FirstOrDefault(d => d.SeriesName == seriesName)
            : q.FirstOrDefault(d => d.IsDefault) ?? q.FirstOrDefault()
              ?? DocumentNumberRangeRepository.StartDefault(_db, documentType, persist);
    }

    public static string Format(DocumentNumberRange range, int num)
    {
        if (DocTypes.Find(range.DocumentType)?.Plain == true)
            return range.Prefix + num.ToString().PadLeft(range.PadLength, '0');

        var parts = new List<string> { range.Prefix };
        if (range.IncludeYear) parts.Add(DateTime.Now.Year.ToString());
        parts.Add(num.ToString().PadLeft(range.PadLength, '0'));
        return string.Join("-", parts);
    }

}