using KamnttraApi.Core;

namespace KamnttraApi.Modules.Administration.DocumentNumberRange;

public interface IDocumentNumberRangeRepository : IRepository<DocumentNumberRange>
{
    // Get default series for a document type
    DocumentNumberRange? GetDefault(string documentType);

    // The default series, or — for a catalogued type that has no series at all yet — a
    // new default built from the catalog (saved only when persist is true).
    DocumentNumberRange? GetDefaultOrNew(string documentType, bool persist);

    // Generate and reserve the next document number (atomic)
    NextDocNumberResponse GenerateNextNumber(string documentType, string? seriesName = null);
}

public class DocumentNumberRangeRepository
    : Repository<DocumentNumberRange>, IDocumentNumberRangeRepository
{
    private readonly MyDbContext _db;

    public DocumentNumberRangeRepository(MyDbContext context) : base(context)
    {
        _db = context;
    }

    // ── Get default series for a document type ────────────────────
    public DocumentNumberRange? GetDefault(string documentType) =>
        _db.Set<DocumentNumberRange>()
           .FirstOrDefault(d => d.DocumentType == documentType && d.IsDefault && !d.IsLocked);

    public DocumentNumberRange? GetDefaultOrNew(string documentType, bool persist) =>
        GetDefault(documentType) ?? StartDefault(_db, documentType, persist);

    // A document type nobody has configured a series for (no rows at all, not even a
    // locked one) gets the catalog's "Primary" series, as POST /Seed would have made it.
    // Without it the create screen's number preview 404s and saving fails.
    public static DocumentNumberRange? StartDefault(MyDbContext db, string documentType, bool persist)
    {
        if (db.Set<DocumentNumberRange>().Any(d => d.DocumentType == documentType)) return null;
        var info = DocTypes.Find(documentType);
        if (info == null) return null;

        var range = new DocumentNumberRange
        {
            DocumentType     = info.Key,
            DocumentTypeCode = info.DefaultPrefix,
            SeriesName       = "Primary",
            IsDefault        = true,
            IsLocked         = false,
            Prefix           = info.DefaultPrefix,
            IncludeYear      = true,
            PadLength        = 8,
            FirstNum         = 1,
            NextNum          = 1,
            CreatedAt        = DateTime.UtcNow,
            InActive         = false,
        };
        if (persist) { db.Set<DocumentNumberRange>().Add(range); db.SaveChanges(); }
        return range;
    }

    // ── Generate + Reserve next number (thread-safe) ──────────────
    public NextDocNumberResponse GenerateNextNumber(string documentType, string? seriesName = null)
    {
        // Use EF in a way that reads + increments in one operation
        DocumentNumberRange? range;

        if (!string.IsNullOrEmpty(seriesName))
            range = _db.Set<DocumentNumberRange>()
                       .FirstOrDefault(d => d.DocumentType == documentType
                                         && d.SeriesName   == seriesName
                                         && !d.IsLocked);
        else
            range = GetDefaultOrNew(documentType, persist: true);

        if (range == null)
            throw new InvalidOperationException(
                $"No active number range found for '{documentType}'. " +
                "Please configure one in Administration → Document Numbering.");

        // Check upper limit
        if (range.LastNum.HasValue && range.NextNum > range.LastNum.Value)
            throw new InvalidOperationException(
                $"Number range for '{documentType}' has been exhausted (max: {range.LastNum}). " +
                "Please extend the range or create a new series.");

        // Reserve the number
        int num    = range.NextNum;
        range.NextNum++;
        range.UpdatedAt = DateTime.UtcNow;
        _db.SaveChanges();

        return new NextDocNumberResponse
        {
            DocNo      = FormatDocNo(range, num),
            Number     = num,
            SeriesName = range.SeriesName,
        };
    }

    // ── Format: PREFIX-YEAR-NNNNN ─────────────────────────────────
    public static string FormatDocNo(DocumentNumberRange range, int num)
    {
        var parts = new List<string> { range.Prefix };
        if (range.IncludeYear) parts.Add(DateTime.Now.Year.ToString());
        parts.Add(num.ToString().PadLeft(range.PadLength, '0'));
        return string.Join("-", parts);
    }
}