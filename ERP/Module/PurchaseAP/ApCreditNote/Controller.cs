using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using KamnttraApi.Core;
using KamnttraApi.Modules.Administration.ApprovalRequest;
using KamnttraApi.Modules.Inventory.ItemsMaster;
using KamnttraApi.Modules.InventoryManagement.InventoryJournal;
using JournalReversal = KamnttraApi.Modules.Financials.JournalEntry.JournalReversal;
using QuestPDF.Fluent;
using BPEntity = KamnttraApi.Modules.BusinessPartners.BusinessPartnersMaster.BusinessPartnersMaster;
using CompanyEntity = KamnttraApi.Modules.Company.Company;
using ApInvoiceLine = KamnttraApi.Modules.PurchaseAP.APInvoice.APInvoiceLine;

namespace KamnttraApi.Modules.PurchaseAP.APCreditNote;

[ApiController]
[Route("[controller]")]
public class APCreditNoteController : ControllerBase
{
    private readonly MyDbContext _db;
    private readonly IMapper     _mapper;
    private readonly IAPCreditNoteJournalService _journalService;
    private readonly IApprovalGateService _approvalGate;
    private readonly IPrintLayoutRenderService _printLayout;
    private readonly IInventoryPostingService _inventoryPosting;

    public APCreditNoteController(MyDbContext db, IMapper mapper, IAPCreditNoteJournalService journalService, IApprovalGateService approvalGate, IPrintLayoutRenderService printLayout, IInventoryPostingService inventoryPosting)
    { _db = db; _mapper = mapper; _journalService = journalService; _approvalGate = approvalGate; _printLayout = printLayout; _inventoryPosting = inventoryPosting; }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var list = await _db.Set<APCreditNote>()
            .Include(x => x.Vendor)
            .Include(x => x.Items).ThenInclude(l => l.Item)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
        return Ok(_mapper.Map<List<APCreditNoteResponse>>(list));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var cn = await _db.Set<APCreditNote>()
            .Include(x => x.Vendor)
            .Include(x => x.Items).ThenInclude(l => l.Item)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (cn == null) return NotFound();
        return Ok(_mapper.Map<APCreditNoteResponse>(cn));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] APCreditNoteRequest dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var vendor = await _db.Set<BPEntity>().FirstOrDefaultAsync(x => x.Id == dto.VendorId);
        if (vendor == null) return BadRequest($"Vendor {dto.VendorId} not found");

        var cn = _mapper.Map<APCreditNote>(dto);
        foreach (var line in cn.Items)
        {
            var item = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(x => x.Id == line.ItemId);
            if (item == null) return BadRequest($"Item {line.ItemId} not found");
            line.ItemCode = item.ItemCode;
            line.ItemName = item.ItemName;
        }

        // A Draft credit note is saved as-is, with no GL movement yet — that
        // only happens when it's posted (here, if not a draft, or later via
        // POST /APCreditNote/{id}/Post).
        bool isDraft = string.Equals(dto.Status, "D", StringComparison.OrdinalIgnoreCase);
        cn.Status = isDraft ? "D" : "O";

        if (isDraft)
        {
            _db.Set<APCreditNote>().Add(cn);
            await _db.SaveChangesAsync();

            var draftCreated = await _db.Set<APCreditNote>()
                .Include(x => x.Vendor)
                .Include(x => x.Items).ThenInclude(l => l.Item)
                .FirstAsync(x => x.Id == cn.Id);

            return CreatedAtAction(nameof(GetById), new { id = cn.Id },
                _mapper.Map<APCreditNoteResponse>(draftCreated));
        }

        // Save the document + its Journal Entry in one transaction (reverse of AP Invoice).
        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            _db.Set<APCreditNote>().Add(cn);
            await _db.SaveChangesAsync();
            await PostCreditNoteAsync(cn, vendor);
            await transaction.CommitAsync();
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return BadRequest(ex.InnerException?.Message ?? ex.Message);
        }

        var created = await _db.Set<APCreditNote>()
            .Include(x => x.Vendor)
            .Include(x => x.Items).ThenInclude(l => l.Item)
            .FirstAsync(x => x.Id == cn.Id);
        return CreatedAtAction(nameof(GetById), new { id = cn.Id },
            _mapper.Map<APCreditNoteResponse>(created));
    }

    // ── POST /APCreditNote/{id}/Post ─── promotes a Draft credit note to
    // Open, running the same Journal Entry posting Create runs for a
    // non-draft credit note.
    [HttpPost("{id:int}/Post")]
    public async Task<IActionResult> Post(int id)
    {
        var cn = await _db.Set<APCreditNote>()
            .Include(x => x.Vendor)
            .Include(x => x.Items).ThenInclude(l => l.Item)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (cn == null) return NotFound();
        if (cn.Status != "D")
            return BadRequest($"Only a Draft document can be posted (current status: {cn.Status}).");

        var gate = await _approvalGate.EvaluateAsync("APCreditNote", cn.Id, cn.DocNum, cn.Total, this.CurrentUserId() ?? 0);
        if (gate.RequiresApproval)
        {
            cn.Status = "P";
            await _db.SaveChangesAsync();
            return Ok(new { message = "Submitted for approval", docNum = cn.DocNum, approvalRequestId = gate.ApprovalRequestId });
        }

        int? jeId = null; string? jeNo = null;
        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            (jeId, jeNo) = await PostCreditNoteAsync(cn, cn.Vendor);
            cn.Status = "O";
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return BadRequest(ex.InnerException?.Message ?? ex.Message);
        }

        return Ok(new { message = "AP Credit Note posted", docNum = cn.DocNum, journalEntryId = jeId, journalNo = jeNo });
    }

    // ── POST /APCreditNote/{id}/Approve ── approves a Pending document and posts it
    [HttpPost("{id:int}/Approve")]
    public async Task<IActionResult> Approve(int id)
    {
        var cn = await _db.Set<APCreditNote>()
            .Include(x => x.Vendor)
            .Include(x => x.Items).ThenInclude(l => l.Item)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (cn == null) return NotFound();
        if (cn.Status != "P")
            return BadRequest($"Only a document pending approval can be approved (current status: {cn.Status}).");

        var userId = this.CurrentUserId();
        if (userId == null) return Forbid();

        var decision = await _approvalGate.DecideAsync("APCreditNote", cn.Id, "Approved", userId.Value, null);
        if (!decision.Success) return BadRequest(decision.Error);

        int? jeId = null; string? jeNo = null;
        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            (jeId, jeNo) = await PostCreditNoteAsync(cn, cn.Vendor);
            cn.Status = "O";
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return BadRequest(ex.InnerException?.Message ?? ex.Message);
        }

        return Ok(new { message = "AP Credit Note approved and posted", docNum = cn.DocNum, journalEntryId = jeId, journalNo = jeNo });
    }

    // ── POST /APCreditNote/{id}/Reject ── rejects a Pending document back to Draft
    [HttpPost("{id:int}/Reject")]
    public async Task<IActionResult> Reject(int id, [FromBody] ApprovalDecisionRequest? body)
    {
        var cn = await _db.Set<APCreditNote>().FindAsync(id);
        if (cn == null) return NotFound();
        if (cn.Status != "P")
            return BadRequest($"Only a document pending approval can be rejected (current status: {cn.Status}).");

        var userId = this.CurrentUserId();
        if (userId == null) return Forbid();

        var decision = await _approvalGate.DecideAsync("APCreditNote", cn.Id, "Rejected", userId.Value, body?.Remarks);
        if (!decision.Success) return BadRequest(decision.Error);

        cn.Status = "D";
        await _db.SaveChangesAsync();

        return Ok(new { message = "AP Credit Note rejected", docNum = cn.DocNum });
    }

    // ── GET /APCreditNote/{id}/CancelInfo ── what cancelling would have to undo: the goods this credit note
    // took out of stock itself. When there are any, Cancel needs a stock mode (see below).
    [HttpGet("{id:int}/CancelInfo")]
    public async Task<IActionResult> CancelInfo(int id)
    {
        var cn = await _db.Set<APCreditNote>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (cn == null) return NotFound();
        var moved = await StockTakenOutAsync(id);
        return Ok(new
        {
            id, docNum = cn.DocNum, status = cn.Status,
            stockLines = moved.Select(s => new { itemCode = s.ItemCode, whsCode = s.WhsCode, quantity = s.OutQty, value = -s.TransValue }),
            stockValue = moved.Sum(s => -s.TransValue),
        });
    }

    // ── POST /APCreditNote/{id}/Cancel ── cancels an Open credit note (Status → X). The document is kept for
    // the record. Its journal entry stays as posted and a reversing entry is posted on the cancel date (the same
    // JournalReversal as Journal Entry → Reverse: debit and credit swapped, linked to the original through
    // BaseDocType "JE-REV"), which puts the payable, expense, inventory and input VAT back. Refused when the
    // cancel date falls in a locked period. DocLinkFilter frees the quantities it copied from its A/P Invoice or
    // Goods Return, so they can be credited again.
    //
    // The reversal puts the value of the goods this credit note took out of stock back on the Inventory
    // account, so the stock has to take that value back too. Body { stockMode } says how:
    //   • "Restock"  — the goods come back into stock at the cost they left at: quantities and costs as before.
    //   • "CostOnly" — quantities stay as they are; the value is spread over the item's stock on hand, raising its
    //                  cost (like a Stock Revaluation). Refused for a standard-cost item or one with nothing on hand.
    // A credit note that moved no stock (services, lines copied from a Goods Return, down payments) needs neither.
    public record CancelRequest(string? StockMode);
    public const string Restock = "Restock", CostOnly = "CostOnly";

    [HttpPost("{id:int}/Cancel")]
    public async Task<IActionResult> Cancel(int id, [FromBody] CancelRequest? body)
    {
        var cn = await _db.Set<APCreditNote>().Include(x => x.Vendor).FirstOrDefaultAsync(x => x.Id == id);
        if (cn == null) return NotFound();
        if (cn.Status == "X")
            return BadRequest($"AP Credit Note {cn.DocNum} is already cancelled.");
        if (cn.Status != "O")
            return BadRequest(cn.Status switch
            {
                "D" => $"AP Credit Note {cn.DocNum} is a draft, so nothing was posted: delete it instead of cancelling it.",
                "P" => $"AP Credit Note {cn.DocNum} is pending approval, so nothing was posted: reject it instead of cancelling it.",
                _   => $"Only an Open document can be cancelled (current status: {cn.Status}).",
            });

        var moved = await StockTakenOutAsync(id);
        var mode  = body?.StockMode;
        if (moved.Count > 0 && mode is not (Restock or CostOnly))
            return BadRequest($"AP Credit Note {cn.DocNum} took goods out of stock. Choose whether cancelling puts the stock back " +
                              $"(stockMode \"{Restock}\") or adjusts cost only (stockMode \"{CostOnly}\").");

        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var today = DateTime.UtcNow;
            if (mode == Restock)
                foreach (var s in moved)
                    await _inventoryPosting.PostInAsync(s.ItemCode!, s.WhsCode!, s.OutQty, s.UnitCost,
                        "AP Credit Note Cancel", "APCreditNote", cn.Id, cn.DocNum, today, cn.Vendor.Code, cn.Vendor.CardName);
            else if (mode == CostOnly)
                foreach (var g in moved.GroupBy(s => s.ItemCode!))
                    await AdjustCostAsync(g.Key, g.Sum(s => -s.TransValue), cn, today);

            var reversals = await ReverseJournalAsync(cn, today, includeVoided: false);

            cn.Status    = "X";
            cn.UpdatedAt = today;
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message = moved.Count == 0 ? "AP Credit Note cancelled"
                        : mode == Restock  ? "AP Credit Note cancelled and its goods put back into stock"
                        :                    "AP Credit Note cancelled and its value added to the item cost",
                docNum = cn.DocNum, status = cn.Status, stockMode = moved.Count == 0 ? null : mode,
                reversals = reversals.Select(r => new { id = r.Id, jrnlNo = r.JrnlNo, reversedJrnlNo = r.RefNo }),
            });
        }
        catch (InvalidOperationException ex)   // includes DocumentRuleException from DocumentLedgerGuard
        {
            await transaction.RollbackAsync();
            return BadRequest(ex.Message);
        }
    }

    // ── POST /APCreditNote/{id}/ReverseVoidedJournal ── repair for a credit note cancelled before cancelling
    // posted a reversal: back then its journal entry was only voided. This makes that entry Open again
    // (GLBalanceSync applies it again) and posts its reversal, dated the day the note was cancelled, so it ends
    // up like a credit note cancelled today. Stock was already dealt with when it was cancelled.
    [HttpPost("{id:int}/ReverseVoidedJournal")]
    public async Task<IActionResult> ReverseVoidedJournal(int id)
    {
        var cn = await _db.Set<APCreditNote>().FirstOrDefaultAsync(x => x.Id == id);
        if (cn == null) return NotFound();
        if (cn.Status != "X")
            return BadRequest($"AP Credit Note {cn.DocNum} isn't cancelled; cancel it instead.");

        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var reversals = await ReverseJournalAsync(cn, cn.UpdatedAt ?? DateTime.UtcNow, includeVoided: true);
            if (reversals.Count == 0)
                return BadRequest($"AP Credit Note {cn.DocNum} has no voided journal entry left to reverse.");
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Ok(new
            {
                message = $"Journal entry of AP Credit Note {cn.DocNum} reopened and reversed",
                docNum = cn.DocNum,
                reversals = reversals.Select(r => new { id = r.Id, jrnlNo = r.JrnlNo, reversedJrnlNo = r.RefNo }),
            });
        }
        catch (InvalidOperationException ex)
        {
            await transaction.RollbackAsync();
            return BadRequest(ex.Message);
        }
    }

    // Adds (not yet saved) a reversing entry for each of the credit note's journal entries that hasn't been
    // reversed. With includeVoided, a voided entry is first made Open again (see ReverseVoidedJournal);
    // otherwise voided entries are left alone — they no longer count in the books.
    private async Task<List<KamnttraApi.Modules.Financials.JournalEntry.JournalEntry>> ReverseJournalAsync(
        APCreditNote cn, DateTime date, bool includeVoided)
    {
        var entries = await _db.Set<KamnttraApi.Modules.Financials.JournalEntry.JournalEntry>()
            .Include(j => j.Lines)
            .Where(j => j.TransType == "APCN" && j.BaseDocEntry == cn.Id && (includeVoided ? j.Status == "V" : j.Status != "V"))
            .OrderBy(j => j.Id)
            .ToListAsync();
        var reversed = await _db.Set<KamnttraApi.Modules.Financials.JournalEntry.JournalEntry>().AsNoTracking()
            .Where(j => j.BaseDocType == JournalReversal.BaseDocType && j.BaseDocEntry != null)
            .Select(j => j.BaseDocEntry!.Value).ToListAsync();
        entries = entries.Where(j => !reversed.Contains(j.Id)).ToList();
        if (entries.Count == 0) return new();

        if (PostingPeriodCheck.LockError(_db, date, "Purchase") is { } locked)
            throw new InvalidOperationException(
                $"AP Credit Note {cn.DocNum} can't be cancelled: {locked} Its journal entry would be reversed in a closed period.");

        var result = new List<KamnttraApi.Modules.Financials.JournalEntry.JournalEntry>();
        foreach (var je in entries)
        {
            if (je.Status == "V") { je.Status = "O"; je.UpdatedAt = DateTime.UtcNow; }
            if (JournalReversal.WhyNot(_db, je) is { } why)
                throw new InvalidOperationException($"Journal entry {je.JrnlNo} can't be reversed: {why}");
            if (result.Count > 0) await _db.SaveChangesAsync();   // the next number counts the reversal just added
            var rev = JournalReversal.Build(_db, je, date.Date, $"AP Credit Note {cn.DocNum} cancelled");
            _db.Set<KamnttraApi.Modules.Financials.JournalEntry.JournalEntry>().Add(rev);
            result.Add(rev);
        }
        return result;
    }

    // The stock ledger rows this credit note's posting wrote (goods leaving stock).
    private Task<List<KamnttraApi.Modules.InventoryManagement.InventoryJournal.InventoryJournal>> StockTakenOutAsync(int id) =>
        _db.Set<KamnttraApi.Modules.InventoryManagement.InventoryJournal.InventoryJournal>().AsNoTracking()
            .Where(s => s.BaseDocEntry == id && s.BaseDocType != null && s.BaseDocType.ToUpper() == "APCREDITNOTE" && s.OutQty > 0)
            .OrderBy(s => s.Id)
            .ToListAsync();

    // Cost-only cancel: puts `value` back onto the item's stock on hand without moving any quantity, the way a
    // Stock Revaluation does — a new item cost, and one zero-quantity ledger row per warehouse holding stock.
    private async Task AdjustCostAsync(string itemCode, decimal value, APCreditNote cn, DateTime date)
    {
        var item   = await _db.Set<ItemsMaster>().FirstAsync(i => i.ItemCode == itemCode);
        var method = Valuation.Of(item.ValuationMethod);
        if (method == Valuation.Standard)
            throw new InvalidOperationException(
                $"{itemCode} is carried at a standard cost, so its cost can't take back the {value:N2}. Cancel with the stock put back instead.");

        var stock  = await _db.Set<KamnttraApi.Modules.Sale.Inventory.Inventory>().Where(b => b.ItemsCode == itemCode).ToListAsync();
        var onHand = method == Valuation.Fifo ? _inventoryPosting.OpenLayers(itemCode).Sum(l => l.RemainingQty) : stock.Sum(b => b.Balance);
        if (onHand <= 0)
            throw new InvalidOperationException(
                $"{itemCode} has no stock on hand to carry the {value:N2}, so its cost can't be adjusted. Cancel with the stock put back instead.");

        var oldCost = method == Valuation.Fifo
            ? _inventoryPosting.OpenLayers(itemCode).Sum(l => l.RemainingQty * l.UnitCost) / onHand
            : item.ItemCost;
        var newCost = oldCost + value / onHand;
        item.ItemCost  = newCost;
        item.UpdatedAt = DateTime.UtcNow;
        if (method == Valuation.Fifo) _inventoryPosting.RevalueLayers(itemCode, newCost);

        foreach (var b in stock.Where(b => b.Balance != 0))
            _db.Set<KamnttraApi.Modules.InventoryManagement.InventoryJournal.InventoryJournal>().Add(new()
            {
                ItemCode     = itemCode,
                WhsCode      = b.WhsCode,
                PostingDate  = date,
                TransType    = "AP Credit Note Cancel (cost)",
                BaseDocType  = "APCreditNote",
                BaseDocEntry = cn.Id,
                BaseDocNum   = cn.DocNum,
                CardCode     = cn.Vendor.Code,
                CardName     = cn.Vendor.CardName,
                InQty        = 0,
                OutQty       = 0,
                UnitCost     = newCost,
                TransValue   = b.Balance * (newCost - oldCost),
                QtyBalance   = b.Balance,
                ValueBalance = b.Balance * newCost,
                CreatedAt    = DateTime.UtcNow,
                InActive     = false,
            });
    }

    /// <summary>Sends the credited goods back out of stock and creates the AP Credit
    /// Note's Journal Entry. Lines copied from a Goods Return already left stock there, and a
    /// down payment never brought any in. Shared by Create (non-draft) and Post (draft → open)
    /// so both post identically.</summary>
    private async Task<(int? jeId, string? jeNo)> PostCreditNoteAsync(APCreditNote cn, BPEntity vendor)
    {
        var stockDate   = cn.PostingDate ?? DateTime.UtcNow;
        var stocked     = await _inventoryPosting.StockedItemsAsync(cn.Items.Select(l => l.ItemCode));
        var stockValues = new Dictionary<APCreditNoteLine, decimal>();
        foreach (var line in cn.Items.Where(l => stocked.Contains(l.ItemCode ?? "") && !IsFrom(l, "GoodsReturn") && !IsFrom(l, "APDownPaymentInvoice")))
        {
            if (await _db.Set<ItemsMaster>().FirstAsync(i => i.ItemCode == line.ItemCode) is var item && BatchTracker.KindOf(item) is { } kind)
                throw new InvalidOperationException(
                    $"{item.ItemCode} is managed by {kind.ToLower()} numbers, which a credit memo can't record. " +
                    "Send it back with a Goods Return first, then copy that return into the credit memo.");
            stockValues[line] = await _inventoryPosting.PostOutAsync(
                line.ItemCode!, await WarehouseOfAsync(line), line.Quantity,
                "AP Credit Note", "APCreditNote", cn.Id, cn.DocNum, stockDate, vendor.Code, vendor.CardName);
        }

        var je = _journalService.CreateJournalEntry(cn, vendor, stockValues);
        je.BaseDocEntry = cn.Id;
        await _db.SaveChangesAsync();
        return (je.Id, je.JrnlNo);
    }

    private static bool IsFrom(APCreditNoteLine line, string baseType) =>
        line.BaseEntry.HasValue && string.Equals(line.BaseType, baseType, StringComparison.OrdinalIgnoreCase);

    // A credit memo line doesn't name a warehouse, so the goods leave the one its A/P Invoice brought them
    // into. A Goods Receipt PO always receives into the default warehouse, whatever its invoice says.
    private async Task<string> WarehouseOfAsync(APCreditNoteLine line)
    {
        string? whs = null;
        if (IsFrom(line, "APInvoice"))
        {
            var invoiced = await _db.Set<ApInvoiceLine>()
                .Where(l => l.APInvoiceId == line.BaseEntry && l.ItemCode == line.ItemCode)
                .Select(l => new { l.WhsCode, l.BaseType }).FirstOrDefaultAsync();
            if (invoiced != null && !string.Equals(invoiced.BaseType, "GoodsReceiptPO", StringComparison.OrdinalIgnoreCase))
                whs = invoiced.WhsCode;
        }
        return await _inventoryPosting.ResolveWarehouseCodeAsync(whs);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] APCreditNoteUpdateRequest dto)
    {
        var cn = await _db.Set<APCreditNote>()
            .Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (cn == null) return NotFound();
        if (cn.Status == "X")
            return BadRequest($"AP Credit Note {cn.DocNum} is cancelled and can't be edited.");

        var vendor = await _db.Set<BPEntity>().FirstOrDefaultAsync(x => x.Id == dto.VendorId);
        if (vendor == null) return BadRequest($"Vendor {dto.VendorId} not found");

        _db.RemoveRange(cn.Items);
        _mapper.Map(dto, cn);
        foreach (var line in cn.Items)
        {
            var item = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(x => x.Id == line.ItemId);
            if (item == null) return BadRequest($"Item {line.ItemId} not found");
            line.ItemCode = item.ItemCode;
            line.ItemName = item.ItemName;
        }

        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{id:int}/Pdf")]
    public async Task<IActionResult> GetPdf(int id)
    {
        var cn = await _db.Set<APCreditNote>()
            .Include(x => x.Vendor)
            .Include(x => x.Items).ThenInclude(l => l.Item)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (cn == null) return NotFound();

        var customHtml = await _printLayout.TryRenderAsync("APCreditNote", cn, cn.Items);
        if (customHtml != null) return Content(customHtml, "text/html");

        var company = await _db.Set<CompanyEntity>().OrderBy(x => x.Id).FirstOrDefaultAsync();
        var pdfBytes = new APCreditNotePdfDocument(cn, company).GeneratePdf();

        return File(pdfBytes, "application/pdf", $"{cn.DocNum}.pdf");
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var cn = await _db.Set<APCreditNote>().FindAsync(id);
        if (cn == null) return NotFound();
        // Its journal entry and the reversal stay in the books together; deleting the note would void only the first.
        if (cn.Status == "X")
            return BadRequest($"AP Credit Note {cn.DocNum} is cancelled and is kept for the record; it can't be deleted.");
        _db.Set<APCreditNote>().Remove(cn);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}