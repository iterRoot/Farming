using System.Text.RegularExpressions;
using KamnttraApi.Services;
using Microsoft.EntityFrameworkCore;

namespace KamnttraApi.Modules.BusinessPartners.BusinessPartnersMaster;

// ═══════════════════════════════════════════════════════════════════
// BUSINESS PARTNER CODE SERIES
//
// A customer, vendor or lead created without a code takes the next one from a
// numbering series — C00001, V00001, L00001 — kept in the same table and screen as the
// document series (Administration → Document Numbering, document types
// BusinessPartnerCustomer / BusinessPartnerVendor / BusinessPartnerLead), so prefix,
// padding and next number are configured in the one place.
//
// The number itself is reserved by IDocumentNumberService, whose reserve is a single
// atomic UPDATE, so two creates at the same moment never receive the same code. A code
// that is already taken (typed in by hand, imported, or created before this existed) is
// skipped — never reused — and a fresh series starts after the highest existing code
// with that prefix. Codes typed in by hand keep working exactly as before.
// ═══════════════════════════════════════════════════════════════════
public interface IBusinessPartnerCodeService
{
    /// <summary>True when a partner of this type (Customer 0 / Vendor 1 / Lead 2) has a code series.</summary>
    bool HasSeries(int typeStatus);

    /// <summary>
    /// Reserves and returns the next free code for the partner type. <paramref name="isTaken"/>
    /// lets a caller that holds unsaved partners (an import) rule out codes the database
    /// cannot see yet. Throws InvalidOperationException if the series is locked or used up.
    /// </summary>
    string Next(int typeStatus, Func<string, bool>? isTaken = null);

    /// <summary>Creates any missing series. Idempotent; leaves existing series untouched.</summary>
    void EnsureSeries();
}

public class BusinessPartnerCodeService : IBusinessPartnerCodeService
{
    public const string CustomerSeries = "BusinessPartnerCustomer";
    public const string VendorSeries   = "BusinessPartnerVendor";
    public const string LeadSeries     = "BusinessPartnerLead";

    // Gives up after this many consecutive codes that are already taken.
    private const int MaxSkips = 10_000;

    private readonly MyDbContext _db;
    private readonly IDocumentNumberService _numbers;

    public BusinessPartnerCodeService(MyDbContext db, IDocumentNumberService numbers)
    {
        _db      = db;
        _numbers = numbers;
    }

    private static string? SeriesKey(int typeStatus) => typeStatus switch
    {
        (int)BPType.Customer => CustomerSeries,
        (int)BPType.Vendor   => VendorSeries,
        (int)BPType.Lead     => LeadSeries,
        _                    => null,
    };

    public bool HasSeries(int typeStatus) => SeriesKey(typeStatus) != null;

    public string Next(int typeStatus, Func<string, bool>? isTaken = null)
    {
        var key = SeriesKey(typeStatus)
            ?? throw new InvalidOperationException(
                $"Business partner type {typeStatus} has no code series; enter a code.");

        EnsureSeries(key);

        for (var i = 0; i < MaxSkips; i++)
        {
            var code = _numbers.Next(key).ToUpperInvariant();

            if (isTaken != null && isTaken(code)) continue;
            if (_db.Set<BusinessPartnersMaster>().AsNoTracking().Any(b => b.Code.ToUpper() == code)) continue;

            return code;
        }

        throw new InvalidOperationException(
            $"Could not find a free business partner code in series '{key}': " +
            "the numbers ahead of the next one are already in use. Raise the series' Next Number.");
    }

    public void EnsureSeries()
    {
        foreach (var key in new[] { CustomerSeries, VendorSeries, LeadSeries })
            EnsureSeries(key);
    }

    // Startup hook (Program.cs): gives an existing database its series before the first
    // request, so current clients need no manual step. Never lets a failure stop startup.
    public static void Seed(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<BusinessPartnerCodeService>>();
        try
        {
            scope.ServiceProvider.GetRequiredService<IBusinessPartnerCodeService>().EnsureSeries();
        }
        catch (Exception ex)
        {
            // e.g. a database whose migrations have not been applied yet
            logger.LogWarning(ex, "Business partner code series seed skipped.");
        }
    }

    // ── Create the default series for one partner type, if it has none ──
    // A series already there (whatever its prefix or settings) is never touched. The
    // first number is one past the highest existing code of the form <prefix><digits>,
    // so the series starts clear of partners created by hand. Written as one INSERT ...
    // ON CONFLICT DO NOTHING so two requests racing to create it cannot fail each other,
    // even inside an import's transaction.
    private void EnsureSeries(string key)
    {
        if (_db.Set<Administration.DocumentNumberRange.DocumentNumberRange>().AsNoTracking()
               .Any(d => d.DocumentType == key))
            return;

        var info   = Administration.DocumentNumberRange.DocTypes.Find(key)!;
        var prefix = info.DefaultPrefix;

        var pattern = new Regex("^" + Regex.Escape(prefix) + @"(\d{1,9})$", RegexOptions.IgnoreCase);
        var highest = _db.Set<BusinessPartnersMaster>().AsNoTracking()
            .Where(b => b.Code.ToUpper().StartsWith(prefix))
            .Select(b => b.Code)
            .AsEnumerable()
            .Select(c => pattern.Match(c))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value))
            .DefaultIfEmpty(0)
            .Max();
        var first = highest + 1;

        var now = DateTime.UtcNow;
        var guid = Guid.NewGuid();
        var pad  = Administration.DocumentNumberRange.DocTypeInfo.PlainPadLength;
        _db.Database.ExecuteSql($"""
            INSERT INTO "KDNR"
                ("GuidId", "CreatedAt", "InActive", "DocumentType", "DocumentTypeCode", "SeriesName",
                 "IsDefault", "IsLocked", "Prefix", "IncludeYear", "PadLength", "FirstNum", "NextNum")
            VALUES
                ({guid}, {now}, false, {key}, {prefix}, 'Primary',
                 true, false, {prefix}, false, {pad}, {first}, {first})
            ON CONFLICT ("DocumentType", "SeriesName") DO NOTHING
            """);
    }
}
