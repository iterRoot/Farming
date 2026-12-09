using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using JournalEntryRow = KamnttraApi.Modules.Financials.JournalEntry.JournalEntry;
using JournalReversal = KamnttraApi.Modules.Financials.JournalEntry.JournalReversal;

namespace KamnttraApi.Modules.Financials.ReverseTransactions;

// ═══════════════════════════════════════════════════════════════
// REVERSE TRANSACTIONS  (route: /ReverseTransaction)
// A register of reversed journal entries, built on the journal entries themselves (no table of its own):
// a reversal is a journal entry with BaseDocType "JE-REV" that points at the entry it cancels.
//
// GET  /ReverseTransaction            → every reversal (filter: from, to, search)
// GET  /ReverseTransaction/{id}       → one reversal with its lines (id = the reversing entry)
// GET  /ReverseTransaction/Eligible   → journal entries that can still be reversed (filter: search)
// POST /ReverseTransaction            → reverse an entry
//
// There is no PUT or DELETE on purpose: a posted reversal is an accounting record, so it is neither edited nor
// removed. A mistaken reversal is corrected by posting a new journal entry.
// ═══════════════════════════════════════════════════════════════
[ApiController]
[Route("[controller]")]
public class ReverseTransactionController : ControllerBase
{
    private readonly MyDbContext _db;
    public ReverseTransactionController(MyDbContext db) => _db = db;

    private IQueryable<ReverseTransactionResponse> Reversals() =>
        from r in _db.Set<JournalEntryRow>().AsNoTracking()
        where r.BaseDocType == JournalReversal.BaseDocType && r.BaseDocEntry != null
        join o in _db.Set<JournalEntryRow>().AsNoTracking() on r.BaseDocEntry!.Value equals o.Id
        select new ReverseTransactionResponse
        {
            Id             = r.Id,
            ReversalJrnlNo = r.JrnlNo,
            ReversalDate   = r.TransDate,
            ReversalStatus = r.Status,
            Memo           = r.Memo,
            OriginalId     = o.Id,
            OriginalJrnlNo = o.JrnlNo,
            OriginalDate   = o.TransDate,
            Amount         = o.TotalDebit,
            Currency       = o.Currency,
        };

    // ── GET /ReverseTransaction ────────────────────────────────
    [HttpGet]
    public IActionResult GetAll([FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null, [FromQuery] string? search = null)
    {
        var q = Reversals();
        if (from != null) q = q.Where(x => x.ReversalDate >= from.Value.Date);
        if (to != null)   q = q.Where(x => x.ReversalDate < to.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(x => x.ReversalJrnlNo.Contains(s) || x.OriginalJrnlNo.Contains(s) || (x.Memo != null && x.Memo.Contains(s)));
        }
        return Ok(q.OrderByDescending(x => x.ReversalDate).ThenByDescending(x => x.Id).ToList());
    }

    // ── GET /ReverseTransaction/{id} ───────────────────────────
    [HttpGet("{id:int}")]
    public IActionResult GetById(int id)
    {
        var head = Reversals().FirstOrDefault(x => x.Id == id);
        if (head == null) return NotFound($"Reversal {id} not found");
        return Ok(WithLines(head));
    }

    // ── GET /ReverseTransaction/Eligible ───────────────────────
    [HttpGet("Eligible")]
    public IActionResult Eligible([FromQuery] string? search = null)
    {
        var reversed = _db.Set<JournalEntryRow>()
            .Where(e => e.BaseDocType == JournalReversal.BaseDocType && e.BaseDocEntry != null)
            .Select(e => e.BaseDocEntry!.Value);

        var q = _db.Set<JournalEntryRow>().AsNoTracking()
            .Where(e => e.TransType != JournalReversal.TransType && e.Status != "V" && !reversed.Contains(e.Id));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(e => e.JrnlNo.Contains(s) || (e.Memo != null && e.Memo.Contains(s)) || (e.RefNo != null && e.RefNo.Contains(s)));
        }

        var list = q.OrderByDescending(e => e.TransDate).ThenByDescending(e => e.Id).Take(100)
            .Select(e => new ReversibleEntryResponse
            {
                Id = e.Id, JrnlNo = e.JrnlNo, TransDate = e.TransDate, Memo = e.Memo, RefNo = e.RefNo,
                Amount = e.TotalDebit, Currency = e.Currency,
            }).ToList();
        return Ok(list);
    }

    // ── POST /ReverseTransaction ───────────────────────────────
    [HttpPost]
    public IActionResult Create([FromBody] ReverseTransactionRequest dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var original = _db.Set<JournalEntryRow>().Include(j => j.Lines).FirstOrDefault(e => e.Id == dto.JournalEntryId);
        if (original == null) return NotFound($"Journal Entry {dto.JournalEntryId} not found");

        var why = JournalReversal.WhyNot(_db, original);
        if (why != null) return BadRequest(why);

        var rev = JournalReversal.Build(_db, original, dto.ReversalDate.Date, dto.Reason);
        _db.Set<JournalEntryRow>().Add(rev);
        _db.SaveChanges();

        var created = Reversals().First(x => x.Id == rev.Id);
        return CreatedAtAction(nameof(GetById), new { id = rev.Id }, WithLines(created));
    }

    private ReverseTransactionDetail WithLines(ReverseTransactionResponse head) => new()
    {
        Id = head.Id, ReversalJrnlNo = head.ReversalJrnlNo, ReversalDate = head.ReversalDate,
        ReversalStatus = head.ReversalStatus, Memo = head.Memo, OriginalId = head.OriginalId,
        OriginalJrnlNo = head.OriginalJrnlNo, OriginalDate = head.OriginalDate,
        Amount = head.Amount, Currency = head.Currency,
        Lines = _db.Set<KamnttraApi.Modules.Financials.JournalEntry.JournalEntryLine>().AsNoTracking()
            .Where(l => l.JournalEntryId == head.Id).OrderBy(l => l.LineNum)
            .Select(l => new ReverseTransactionLine
            {
                LineNum = l.LineNum, AccountCode = l.AccountCode, AccountName = l.AccountName,
                Debit = l.Debit, Credit = l.Credit, LineMemo = l.LineMemo,
            }).ToList(),
    };
}
