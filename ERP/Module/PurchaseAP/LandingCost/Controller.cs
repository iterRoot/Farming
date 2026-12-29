using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using KamnttraApi.Modules.Administration.DocumentNumberRange;
using KamnttraApi.Modules.Inventory.ItemsMaster;
using KamnttraApi.Modules.PurchaseAP.APInvoice;
using BPEntity = KamnttraApi.Modules.BusinessPartners.BusinessPartnersMaster.BusinessPartnersMaster;
using GoodsReceiptPOEntity = KamnttraApi.Modules.PurchaseAP.GoodsReceiptPO.GoodsReceiptPO;

namespace KamnttraApi.Modules.PurchaseAP.LandingCost;

[ApiController]
[Route("[controller]")]
public class LandingCostController : ControllerBase
{
    private readonly MyDbContext            _db;
    private readonly IMapper                _mapper;
    private readonly ILandedCostJournalService _journalService;
    private readonly IDocumentNumberRangeRepository _docNums;
    private readonly IAPInvoiceJournalService _invoiceJournal;

    public LandingCostController(MyDbContext db, IMapper mapper, ILandedCostJournalService journalService,
        IDocumentNumberRangeRepository docNums, IAPInvoiceJournalService invoiceJournal)
    {
        _db             = db;
        _mapper         = mapper;
        _journalService = journalService;
        _docNums        = docNums;
        _invoiceJournal = invoiceJournal;
    }

    // ── GET /LandingCost ─────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var list = await _db.Set<LandedCost>()
            .Include(x => x.Vendor)
            .Include(x => x.BaseDocs).ThenInclude(b => b.GoodsReceiptPO)
            .Include(x => x.CostLines)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();

        return Ok(_mapper.Map<List<LandedCostResponse>>(list));
    }

    // ── GET /LandingCost/{id} ────────────────────────────────────
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var lc = await Load(id);
        if (lc == null) return NotFound();
        return Ok(_mapper.Map<LandedCostResponse>(lc));
    }

    // ── POST /LandingCost ────────────────────────────────────────
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] LandedCostRequest dto)
    {
        var validation = await ValidateAsync(dto);
        if (validation != null) return validation;

        var vendor = await _db.Set<BPEntity>().FirstAsync(x => x.Id == dto.VendorId);

        string docNum;
        try { docNum = _docNums.GenerateNextNumber("LandingCost").DocNo; }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }

        var lc = new LandedCost
        {
            PostingDate = dto.PostingDate,
            DocDate     = dto.DocDate,
            Status      = "D",
            VendorId    = dto.VendorId,
            Remarks     = dto.Remarks,
            Total       = dto.CostLines.Sum(c => c.Amount),
            DocNum      = docNum,
            CreatedAt   = DateTime.UtcNow,
            InActive    = false,
        };

        lc.BaseDocs = dto.GoodsReceiptPOIds.Distinct()
            .Select(id => new LandedCostBaseDoc { GoodsReceiptPOId = id })
            .ToList();

        lc.CostLines = dto.CostLines
            .Select(c => new LandedCostLine { CostType = c.CostType, Amount = c.Amount, Remarks = c.Remarks })
            .ToList();

        _db.Set<LandedCost>().Add(lc);
        await _db.SaveChangesAsync();

        var created = await Load(lc.Id);
        return CreatedAtAction(nameof(GetById), new { id = lc.Id }, _mapper.Map<LandedCostResponse>(created));
    }

    // ── PUT /LandingCost/{id} ────────────────────────────────────
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] LandedCostRequest dto)
    {
        var lc = await Load(id);
        if (lc == null) return NotFound();
        if (lc.Status != "D") return BadRequest("Only a Draft Landed Cost can be edited.");

        var validation = await ValidateAsync(dto);
        if (validation != null) return validation;

        lc.PostingDate = dto.PostingDate;
        lc.DocDate     = dto.DocDate;
        lc.VendorId    = dto.VendorId;
        lc.Remarks     = dto.Remarks;
        lc.Total       = dto.CostLines.Sum(c => c.Amount);
        lc.UpdatedAt   = DateTime.UtcNow;

        _db.RemoveRange(lc.BaseDocs);
        _db.RemoveRange(lc.CostLines);
        lc.BaseDocs = dto.GoodsReceiptPOIds.Distinct()
            .Select(gid => new LandedCostBaseDoc { GoodsReceiptPOId = gid })
            .ToList();
        lc.CostLines = dto.CostLines
            .Select(c => new LandedCostLine { CostType = c.CostType, Amount = c.Amount, Remarks = c.Remarks })
            .ToList();

        await _db.SaveChangesAsync();
        return NoContent();
    }

    // ── DELETE /LandingCost/{id} ─────────────────────────────────
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var lc = await _db.Set<LandedCost>().FindAsync(id);
        if (lc == null) return NotFound();
        if (lc.Status != "D") return BadRequest("Only a Draft Landed Cost can be deleted — it has already adjusted item costs and posted a journal entry.");

        _db.Set<LandedCost>().Remove(lc);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // ── POST /LandingCost/{id}/Post ──────────────────────────────
    // Allocates every cost line across all base receipts' lines by each
    // line's own net value share (its Total after the line discount, or Quantity * Price
    // when it has none — what the receipt really cost, not its list price), adds the resulting per-unit
    // amount onto ItemsMaster.ItemCost, and posts the Dr-Inventory/Cr-clearing
    // journal entry — same shape GoodsReceiptPO itself posts.
    // It also bills the landed cost's vendor: an Open A/P Invoice, one line per cost line written with
    // the service item in the body's billItemId, whose journal entry clears GR/IR against Accounts
    // Payable. Without it nothing would be owed to that vendor and it couldn't be paid.
    [HttpPost("{id:int}/Post")]
    public async Task<IActionResult> Post(int id, [FromBody] LandedCostPostRequest? body = null)
    {
        var lc = await Load(id);
        if (lc == null) return NotFound();
        if (lc.Status != "D") return BadRequest("Only a Draft Landed Cost can be posted.");

        if (body?.BillItemId is not int billItemId || billItemId <= 0)
            return BadRequest("Choose the service item to bill the vendor with (for example \"Delivery service\").");
        var billItem = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(x => x.Id == billItemId);
        if (billItem == null) return BadRequest($"Item {billItemId} not found.");
        if (PurchaseLineAccounts.IsStocked(billItem))
            return BadRequest($"{billItem.ItemCode} is a stock item. Bill landed costs with a service or non-stock item.");
        if (!lc.BaseDocs.Any()) return BadRequest("Add at least one Goods Receipt PO to allocate costs against.");
        if (!lc.CostLines.Any()) return BadRequest("Add at least one cost line.");

        var totalCost = lc.CostLines.Sum(c => c.Amount);
        if (totalCost <= 0) return BadRequest("Total landed cost must be greater than zero.");

        var allLines = lc.BaseDocs.SelectMany(b => b.GoodsReceiptPO.Lines).ToList();
        if (!allLines.Any()) return BadRequest("The selected Goods Receipt PO(s) have no lines to allocate against.");

        var totalValue = allLines.Sum(l => Math.Max(0m, PurchaseLineCost.LineValue(l.Quantity, l.Price, l.Total)));
        if (totalValue <= 0) return BadRequest("The selected receipts have no value to allocate against.");

        var notAverage = allLines.Where(l => KamnttraApi.Modules.InventoryManagement.InventoryJournal.Valuation.Of(l.Item.ValuationMethod)
                                             != KamnttraApi.Modules.InventoryManagement.InventoryJournal.Valuation.MovingAverage)
                                 .Select(l => l.ItemCode ?? l.Item.ItemCode).Distinct().ToList();
        if (notAverage.Count > 0)
            return BadRequest($"Landed costs can only be applied to moving-average items; {string.Join(", ", notAverage)} {(notAverage.Count == 1 ? "uses" : "use")} standard or FIFO costing.");

        var allocations = new List<LandedCostAllocationResponse>();

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            foreach (var line in allLines)
            {
                var lineValue  = Math.Max(0m, PurchaseLineCost.LineValue(line.Quantity, line.Price, line.Total));
                var allocated  = Math.Round(totalCost * (lineValue / totalValue), 2);
                var unitAdd    = line.Quantity > 0 ? allocated / line.Quantity : 0;

                line.Item.ItemCost  += unitAdd;
                line.Item.UpdatedAt  = DateTime.UtcNow;

                allocations.Add(new LandedCostAllocationResponse
                {
                    ItemCode      = line.ItemCode ?? line.Item.ItemCode,
                    ItemName      = line.ItemName,
                    Quantity      = line.Quantity,
                    LineValue     = lineValue,
                    AllocatedCost = allocated,
                    UnitCostAdded = unitAdd,
                    NewItemCost   = line.Item.ItemCost,
                });
            }

            var vendor = await _db.Set<BPEntity>().FirstAsync(x => x.Id == lc.VendorId);
            var je = _journalService.CreateJournalEntry(lc, vendor);

            lc.Status     = "O";
            lc.Total      = totalCost;
            lc.UpdatedAt  = DateTime.UtcNow;

            await _db.SaveChangesAsync();

            var invoice = await BillVendorAsync(lc, vendor, billItem, totalCost);

            await tx.CommitAsync();

            return Ok(new
            {
                message        = $"Landed cost posted and billed to {vendor.CardName} on {invoice.DocNum}.",
                journalEntryId = je.Id,
                apInvoiceId    = invoice.Id,
                apInvoiceDocNum = invoice.DocNum,
                allocations,
            });
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync();
            return BadRequest(ex.Message);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // The vendor's bill for a landed cost: an Open A/P Invoice, one service line per cost line. Each line
    // points back at the landed cost (BaseType "LandedCost"), so its journal entry debits GR/IR instead of
    // Purchase Expense and it moves no stock: together with the landed cost's own entry
    // (Dr Inventory / Cr GR/IR) that leaves Dr Inventory / Cr Accounts Payable for the vendor.
    private async Task<APInvoice.APInvoice> BillVendorAsync(LandedCost lc, BPEntity vendor, ItemsMaster billItem, decimal totalCost)
    {
        var date = lc.PostingDate ?? lc.DocDate ?? DateTime.UtcNow;
        var invoice = new APInvoice.APInvoice
        {
            DocNum      = _docNums.GenerateNextNumber("ApInvoice").DocNo,
            VendorId    = vendor.Id,
            PostingDate = date,
            DueDate     = date,
            Status      = "O",
            Type        = "Service",
            Total       = totalCost,
            Remarks     = Clip($"Landed Cost {lc.DocNum}" + (string.IsNullOrWhiteSpace(lc.Remarks) ? "" : $": {lc.Remarks}"), 500),
            CreatedAt   = DateTime.UtcNow,
        };
        foreach (var cost in lc.CostLines)
        {
            invoice.Items.Add(new APInvoiceLine
            {
                ItemId      = billItem.Id,
                ItemCode    = billItem.ItemCode,
                ItemName    = billItem.ItemName,
                Quantity    = 1,
                Price       = cost.Amount,
                Total       = cost.Amount,
                BaseEntry   = lc.Id,
                BaseType    = APInvoiceJournalService.LandedCostBaseType,
                DocCurrency = "USD",
                FreeText    = Clip($"{cost.CostType} for Landed Cost {lc.DocNum}" + (string.IsNullOrWhiteSpace(cost.Remarks) ? "" : $": {cost.Remarks}"), 254),
                CreatedAt   = DateTime.UtcNow,
            });
        }

        _db.Set<APInvoice.APInvoice>().Add(invoice);
        await _db.SaveChangesAsync();

        var je = _invoiceJournal.CreateJournalEntry(invoice, vendor);
        je.BaseDocEntry = invoice.Id;
        await _db.SaveChangesAsync();
        return invoice;
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];

    private async Task<LandedCost?> Load(int id) =>
        await _db.Set<LandedCost>()
            .Include(x => x.Vendor)
            .Include(x => x.BaseDocs).ThenInclude(b => b.GoodsReceiptPO).ThenInclude(g => g.Lines).ThenInclude(l => l.Item)
            .Include(x => x.CostLines)
            .FirstOrDefaultAsync(x => x.Id == id);

    private async Task<IActionResult?> ValidateAsync(LandedCostRequest dto)
    {
        var vendorExists = await _db.Set<BPEntity>().AnyAsync(x => x.Id == dto.VendorId);
        if (!vendorExists) return BadRequest("Vendor not found.");

        if (dto.GoodsReceiptPOIds == null || !dto.GoodsReceiptPOIds.Any())
            return BadRequest("At least one Goods Receipt PO is required.");

        var distinctIds  = dto.GoodsReceiptPOIds.Distinct().ToList();
        var foundReceipts = await _db.Set<GoodsReceiptPOEntity>().CountAsync(x => distinctIds.Contains(x.Id));
        if (foundReceipts != distinctIds.Count)
            return BadRequest("One or more Goods Receipt POs were not found.");

        if (dto.CostLines == null || !dto.CostLines.Any())
            return BadRequest("At least one cost line is required.");

        foreach (var c in dto.CostLines)
        {
            if (!LandedCostTypes.All.Contains(c.CostType))
                return BadRequest($"Cost type must be one of: {string.Join(", ", LandedCostTypes.All)}");
            if (c.Amount <= 0)
                return BadRequest("Each cost line's amount must be greater than zero.");
        }

        return null;
    }
}
