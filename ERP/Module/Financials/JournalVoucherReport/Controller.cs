using KamnttraApi.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Voucher     = KamnttraApi.Modules.Financials.JournalVoucher.JournalVoucher;
using VoucherLine = KamnttraApi.Modules.Financials.JournalVoucher.JournalVoucherLine;

namespace KamnttraApi.Modules.Financials.JournalVoucherReport;

// ═══════════════════════════════════════════════════════════════
// JOURNAL VOUCHER REPORT  (route: /JournalVoucherReport)
// Read-only reporting over the journal vouchers (KJVH / JVH1); it owns no table.
// GET /JournalVoucherReport            → vouchers (one row each) with totals
// GET /JournalVoucherReport/Summary    → counts and totals per status, plus what needs attention
// GET /JournalVoucherReport/ByAccount  → debit / credit / net per G/L account
// GET /JournalVoucherReport/Unbalanced → vouchers whose lines don't balance
//
// Shared filters: from, to (voucher date, both days included), status (D draft / P posted / V void),
// approvalStatus (N / P / A / R), costCenter, project. The list also takes account, search and take.
// Void vouchers are left out of ByAccount and Unbalanced unless status=V is asked for.
// Permission: the same as the vouchers themselves (fin.journalVouchers, Read).
// ═══════════════════════════════════════════════════════════════
[ApiController]
[Route("[controller]")]
public class JournalVoucherReportController : ControllerBase
{
    private static readonly string[] Statuses  = { "D", "P", "V" };
    private static readonly string[] Approvals = { "N", "P", "A", "R" };

    private readonly MyDbContext _db;
    public JournalVoucherReportController(MyDbContext db) => _db = db;

    // Null when the filters are fine, otherwise what to tell the caller.
    private static string? Check(DateTime? from, DateTime? to, string? status, string? approvalStatus)
    {
        if (from != null && to != null && from.Value.Date > to.Value.Date) return "'from' can't be later than 'to'.";
        if (!string.IsNullOrWhiteSpace(status) && !Statuses.Contains(status.Trim().ToUpperInvariant()))
            return "Status must be D (draft), P (posted) or V (void).";
        if (!string.IsNullOrWhiteSpace(approvalStatus) && !Approvals.Contains(approvalStatus.Trim().ToUpperInvariant()))
            return "Approval status must be N, P, A or R.";
        return null;
    }

    // The vouchers the filters describe. Without an explicit status a void voucher is kept only when keepVoid is set.
    private IQueryable<Voucher> Vouchers(DateTime? from, DateTime? to, string? status, string? approvalStatus,
                                         string? costCenter, string? project, bool keepVoid)
    {
        var q = _db.Set<Voucher>().AsNoTracking().AsQueryable();
        if (from != null) { var f = from.Value.Date;               q = q.Where(v => v.VoucherDate >= f); }
        if (to   != null) { var t = to.Value.Date.AddDays(1);      q = q.Where(v => v.VoucherDate <  t); }

        if (!string.IsNullOrWhiteSpace(status)) { var s = status.Trim().ToUpperInvariant(); q = q.Where(v => v.Status == s); }
        else if (!keepVoid)                     q = q.Where(v => v.Status != "V");

        if (!string.IsNullOrWhiteSpace(approvalStatus)) { var a = approvalStatus.Trim().ToUpperInvariant(); q = q.Where(v => v.ApprovalStatus == a); }
        if (!string.IsNullOrWhiteSpace(costCenter)) { var c = costCenter.Trim(); q = q.Where(v => v.CostCenter == c || v.Lines.Any(l => l.CostCenter == c)); }
        if (!string.IsNullOrWhiteSpace(project))    { var p = project.Trim();    q = q.Where(v => v.ProjectCode == p || v.Lines.Any(l => l.Project == p)); }
        return q;
    }

    // ── GET /JournalVoucherReport ──────────────────────────────
    [HttpGet]
    public IActionResult GetAll(
        [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null,
        [FromQuery] string? status = null, [FromQuery] string? approvalStatus = null,
        [FromQuery] string? account = null, [FromQuery] string? costCenter = null, [FromQuery] string? project = null,
        [FromQuery] string? search = null, [FromQuery] int take = 500)
    {
        if (Check(from, to, status, approvalStatus) is { } problem) return BadRequest(problem);

        var q = Vouchers(from, to, status, approvalStatus, costCenter, project, keepVoid: true);
        if (!string.IsNullOrWhiteSpace(account)) { var a = account.Trim(); q = q.Where(v => v.Lines.Any(l => l.AccountCode == a)); }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(v => v.VoucherNo.Contains(s) || (v.RefNo != null && v.RefNo.Contains(s))
                          || (v.Description != null && v.Description.Contains(s)) || (v.Memo != null && v.Memo.Contains(s)));
        }

        var rows = q.OrderByDescending(v => v.VoucherDate).ThenByDescending(v => v.Id)
            .Take(Math.Clamp(take, 1, 2000))
            .Select(v => new
            {
                v.Id, v.VoucherNo, v.VoucherDate, v.RefNo, v.Description, v.Currency,
                v.TotalDebit, v.TotalCredit, Difference = v.TotalDebit - v.TotalCredit,
                v.Status, v.ApprovalStatus, v.ProjectCode, v.CostCenter,
                LineCount = v.Lines.Count,
                v.PostedToJournalEntryId, v.PostedDate,
            })
            .ToList();
        return Ok(rows);
    }

    // ── GET /JournalVoucherReport/Summary ──────────────────────
    [HttpGet("Summary")]
    public IActionResult GetSummary(
        [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null,
        [FromQuery] string? status = null, [FromQuery] string? approvalStatus = null,
        [FromQuery] string? costCenter = null, [FromQuery] string? project = null)
    {
        if (Check(from, to, status, approvalStatus) is { } problem) return BadRequest(problem);

        var q = Vouchers(from, to, status, approvalStatus, costCenter, project, keepVoid: true);

        var byStatus = q.GroupBy(v => v.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), TotalDebit = g.Sum(v => v.TotalDebit), TotalCredit = g.Sum(v => v.TotalCredit) })
            .OrderBy(x => x.Status)
            .ToList();

        return Ok(new
        {
            Total            = byStatus.Sum(x => x.Count),
            ByStatus         = byStatus,
            PendingApproval  = q.Count(v => v.ApprovalStatus == "P"),
            Rejected         = q.Count(v => v.ApprovalStatus == "R"),
            // A draft or posted voucher whose header totals disagree.
            OutOfBalance     = q.Count(v => v.Status != "V" && v.TotalDebit != v.TotalCredit),
        });
    }

    // ── GET /JournalVoucherReport/ByAccount ────────────────────
    [HttpGet("ByAccount")]
    public IActionResult GetByAccount(
        [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null,
        [FromQuery] string? status = null, [FromQuery] string? approvalStatus = null,
        [FromQuery] string? account = null, [FromQuery] string? costCenter = null, [FromQuery] string? project = null)
    {
        if (Check(from, to, status, approvalStatus) is { } problem) return BadRequest(problem);

        IQueryable<VoucherLine> lines = Vouchers(from, to, status, approvalStatus, costCenter, project, keepVoid: false)
            .SelectMany(v => v.Lines);
        if (!string.IsNullOrWhiteSpace(account)) { var a = account.Trim(); lines = lines.Where(l => l.AccountCode == a); }

        var rows = lines.GroupBy(l => new { l.AccountCode, l.AccountName })
            .Select(g => new
            {
                g.Key.AccountCode, g.Key.AccountName,
                Debit  = g.Sum(l => l.Debit),
                Credit = g.Sum(l => l.Credit),
                Net    = g.Sum(l => l.Debit) - g.Sum(l => l.Credit),
                Vouchers = g.Select(l => l.JournalVoucherId).Distinct().Count(),
            })
            .OrderBy(x => x.AccountCode)
            .ToList();

        return Ok(new
        {
            Accounts    = rows,
            TotalDebit  = rows.Sum(r => r.Debit),
            TotalCredit = rows.Sum(r => r.Credit),
        });
    }

    // ── GET /JournalVoucherReport/Unbalanced ───────────────────
    [HttpGet("Unbalanced")]
    public IActionResult GetUnbalanced(
        [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null,
        [FromQuery] string? status = null, [FromQuery] string? approvalStatus = null,
        [FromQuery] string? costCenter = null, [FromQuery] string? project = null)
    {
        if (Check(from, to, status, approvalStatus) is { } problem) return BadRequest(problem);

        var rows = Vouchers(from, to, status, approvalStatus, costCenter, project, keepVoid: false)
            .Select(v => new
            {
                v.Id, v.VoucherNo, v.VoucherDate, v.Status, v.Currency,
                v.TotalDebit, v.TotalCredit,
                LinesDebit  = v.Lines.Sum(l => l.Debit),
                LinesCredit = v.Lines.Sum(l => l.Credit),
            })
            .Where(x => x.LinesDebit != x.LinesCredit || x.TotalDebit != x.TotalCredit || x.TotalDebit != x.LinesDebit)
            .OrderByDescending(x => x.VoucherDate).ThenByDescending(x => x.Id)
            .Take(2000)
            .ToList()
            .Select(x => new
            {
                x.Id, x.VoucherNo, x.VoucherDate, x.Status, x.Currency,
                x.TotalDebit, x.TotalCredit, x.LinesDebit, x.LinesCredit,
                LinesDifference = x.LinesDebit - x.LinesCredit,
            });
        return Ok(rows);
    }
}
