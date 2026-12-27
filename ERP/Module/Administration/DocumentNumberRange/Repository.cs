using KamnttraApi.Core;
using Microsoft.EntityFrameworkCore;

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
            IncludeYear      = !info.Plain,
            PadLength        = info.Plain ? DocTypeInfo.PlainPadLength : 8,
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

        // Reserve the number (single atomic UPDATE — see Reserve)
        int num = Reserve(_db, range);

        return new NextDocNumberResponse
        {
            DocNo      = FormatDocNo(range, num),
            Number     = num,
            SeriesName = range.SeriesName,
        };
    }

    // ── Reserve one number from a series, safe under concurrency ───
    // The read-increment-save this replaced let two requests read the same NextNum and
    // hand out the same number. A single UPDATE ... RETURNING takes the row lock, so a
    // second caller waits for the first and then sees the incremented value; the limit
    // and lock checks are part of the same statement. Inside a transaction the lock is
    // held until it ends, so a rolled-back caller gives its number back.
    // Returns the number reserved; throws InvalidOperationException when the series is
    // locked or used up.
    public static int Reserve(MyDbContext db, DocumentNumberRange range)
    {
        var now = DateTime.UtcNow;
        var reserved = db.Database
            .SqlQuery<int>($"""
                UPDATE "KDNR"
                   SET "NextNum" = "NextNum" + 1, "UpdatedAt" = {now}
                 WHERE "Id" = {range.Id}
                   AND NOT "IsLocked"
                   AND ("LastNum" IS NULL OR "NextNum" <= "LastNum")
                RETURNING "NextNum" - 1 AS "Value"
                """)
            .ToList();

        // The row changed behind EF's back; drop the stale copy so the next read is fresh.
        var entry = db.Entry(range);
        if (entry.State != EntityState.Detached)
            entry.State = EntityState.Detached;

        if (reserved.Count == 0)
        {
            var current = db.Set<DocumentNumberRange>().AsNoTracking().FirstOrDefault(d => d.Id == range.Id);
            if (current is { IsLocked: true })
                throw new InvalidOperationException(
                    $"Series '{current.SeriesName}' for '{current.DocumentType}' is locked.");
            throw new InvalidOperationException(
                $"Number range for '{range.DocumentType}' has been exhausted (max: {current?.LastNum ?? range.LastNum}). " +
                "Please extend the range or create a new series.");
        }
        return reserved[0];
    }

    // ── Format: PREFIX-YEAR-NNNNN (plain series: PREFIXNNNNN) ─────
    public static string FormatDocNo(DocumentNumberRange range, int num)
    {
        if (DocTypes.Find(range.DocumentType)?.Plain == true)
            return range.Prefix + num.ToString().PadLeft(range.PadLength, '0');

        var parts = new List<string> { range.Prefix };
        if (range.IncludeYear) parts.Add(DateTime.Now.Year.ToString());
        parts.Add(num.ToString().PadLeft(range.PadLength, '0'));
        return string.Join("-", parts);
    }
}