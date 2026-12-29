using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using KamnttraApi.Modules.Administration.DocumentNumberRange;
using KamnttraApi.Modules.Financials.GLAccountDetermination;
using KamnttraApi.Modules.Financials.JournalEntry;
using KamnttraApi.Modules.Inventory.ItemsMaster;
using KamnttraApi.Modules.InventoryManagement.InventoryJournal;
using KamnttraApi.Modules.PurchaseAP.APInvoice;
using KamnttraApi.Modules.PurchaseAP.LandedCostType;
using KamnttraApi.Modules.PurchaseAP.APCreditNote;
using KamnttraApi.Modules.InventoryManagement.PriceLists;
using AttachmentStorage = KamnttraApi.Modules.Administration.Attachment.AttachmentStorage;
using BPEntity = KamnttraApi.Modules.BusinessPartners.BusinessPartnersMaster.BusinessPartnersMaster;
using GoodsReceiptPOEntity = KamnttraApi.Modules.PurchaseAP.GoodsReceiptPO.GoodsReceiptPO;
using InventoryBalance = KamnttraApi.Modules.Sale.Inventory.Inventory;
using StockLedger = KamnttraApi.Modules.InventoryManagement.InventoryJournal.InventoryJournal;
using CostTypeEntity = KamnttraApi.Modules.PurchaseAP.LandedCostType.LandedCostType;
using DutyGroupEntity = KamnttraApi.Modules.Inventory.DutyGroups.DutyGroup;

namespace KamnttraApi.Modules.PurchaseAP.LandingCost;

// Landed Costs (Purchasing – A/P › Landed Costs), modelled on SAP Business One for a perpetual-inventory
// company:
//   • General area — broker, dates, reference, the broker's File No., journal remarks;
//   • Items        — one row per stock line of the base Goods Receipt POs, with its share of the costs;
//   • Costs        — cost lines, each split by its own method (cash value, quantity, weight, volume, equal);
//   • Vendors      — the goods suppliers on the receipts;
//   • Details      — bill of lading number and transport type;
//   • Customs      — each item's duty group and rate, projected and actual customs (Phase 2);
//   • Attachments.
// Posting raises each item's moving-average cost, writes value-only stock ledger rows, posts the journal
// entry, closes the receipts for further landed costs and bills the broker on an A/P service invoice.
[ApiController]
[Route("[controller]")]
public class LandingCostController : ControllerBase
{
    private readonly MyDbContext                    _db;
    private readonly ILandedCostJournalService      _journalService;
    private readonly IDocumentNumberRangeRepository _docNums;
    private readonly IAPInvoiceJournalService       _invoiceJournal;
    private readonly AttachmentStorage              _storage;
    private readonly IAPCreditNoteJournalService    _creditJournal;

    /// <summary>The company's local currency: what landed costs allocate and post in.</summary>
    public const string LocalCurrency = "USD";

    public LandingCostController(MyDbContext db, ILandedCostJournalService journalService,
        IDocumentNumberRangeRepository docNums, IAPInvoiceJournalService invoiceJournal, AttachmentStorage storage,
        IAPCreditNoteJournalService creditJournal)
    {
        _creditJournal  = creditJournal;
        _db             = db;
        _journalService = journalService;
        _docNums        = docNums;
        _invoiceJournal = invoiceJournal;
        _storage        = storage;
    }

    // ══════════════════════════════════════════════════════════════
    // READ
    // ══════════════════════════════════════════════════════════════

    // ── GET /LandingCost ─────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var list = await _db.Set<LandedCost>()
            .Include(x => x.Vendor)
            .Include(x => x.BaseDocs).ThenInclude(b => b.GoodsReceiptPO).ThenInclude(g => g.Vendor)
            .Include(x => x.CostLines)
            .AsSplitQuery()
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();

        return Ok(list.Select(lc => Summary(lc)).ToList());
    }

    // ── GET /LandingCost/{id} ────────────────────────────────────
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var lc = await Load(id);
        if (lc == null) return NotFound();
        return Ok(await Describe(lc, lc.Items.ToList(), Array.Empty<string>()));
    }

    // ── GET /LandingCost/Receipts ────────────────────────────────
    // Goods Receipt POs to copy from, each with whether it is closed for landed costs and
    // which posted landed costs already charged it.
    [HttpGet("Receipts")]
    public async Task<IActionResult> Receipts()
    {
        var receipts = await _db.Set<GoodsReceiptPOEntity>()
            .Include(g => g.Vendor)
            .Where(g => g.Status == "O" || g.Status == "C")
            .OrderByDescending(g => g.Id)
            .ToListAsync();

        var charged = await _db.Set<LandedCostBaseDoc>()
            .Where(b => b.LandedCost.Status != "D")
            .Select(b => new { b.GoodsReceiptPOId, b.LandedCost.DocNum })
            .ToListAsync();

        return Ok(receipts.Select(g => new LandedCostReceiptResponse
        {
            Id = g.Id, DocNum = g.DocNum, PostingDate = g.PostingDate, VendorName = g.Vendor?.CardName,
            Total = g.Total, LandedCostClosed = g.LandedCostClosed,
            PostedLandedCosts = charged.Where(c => c.GoodsReceiptPOId == g.Id).Select(c => c.DocNum).ToList(),
        }));
    }

    // ── POST /LandingCost/Receipts/{id}/Open | Close ─────────────
    // SAP "Open for Landed Costs" / "Close for Landed Costs".
    [HttpPost("Receipts/{id:int}/Open")]
    public Task<IActionResult> OpenReceipt(int id) => SetReceiptClosed(id, false);

    [HttpPost("Receipts/{id:int}/Close")]
    public Task<IActionResult> CloseReceipt(int id) => SetReceiptClosed(id, true);

    private async Task<IActionResult> SetReceiptClosed(int id, bool closed)
    {
        var gr = await _db.Set<GoodsReceiptPOEntity>().FindAsync(id);
        if (gr == null) return NotFound();
        gr.LandedCostClosed = closed;
        gr.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Ok(new { id, gr.DocNum, landedCostClosed = closed,
            message = $"{gr.DocNum} is {(closed ? "closed" : "open")} for landed costs." });
    }

    // ── POST /LandingCost/Preview ────────────────────────────────
    // SAP "Recalculate": how the costs would split, without saving anything.
    [HttpPost("Preview")]
    public async Task<IActionResult> Preview([FromBody] LandedCostRequest dto)
    {
        var error = await ValidateAsync(dto, requireBroker: false, currentId: null);
        if (error != null) return BadRequest(error);

        var lc = new LandedCost { DocNum = "", Status = "D" };
        Apply(lc, dto);
        await InheritFromBase(lc);
        lc.CostLines = await CostLinesFrom(dto, lc.ExchangeRate);
        var (items, problems) = await BuildItemsAsync(dto.GoodsReceiptPOIds.Distinct().ToList(), lc.CostLines.ToList(), dto.ExcludedReceiptLineIds.ToHashSet(), CustomsOf(lc, dto.ItemOverrides));
        lc.BaseDocs = dto.GoodsReceiptPOIds.Distinct().Select(gid => new LandedCostBaseDoc { GoodsReceiptPOId = gid }).ToList();
        if (dto.VendorId > 0) lc.Vendor = (await _db.Set<BPEntity>().FirstOrDefaultAsync(x => x.Id == dto.VendorId))!;
        return Ok(await Describe(lc, items, problems));
    }

    // ══════════════════════════════════════════════════════════════
    // WRITE
    // ══════════════════════════════════════════════════════════════

    // ── POST /LandingCost ────────────────────────────────────────
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] LandedCostRequest dto)
    {
        var error = await ValidateAsync(dto, requireBroker: true, currentId: null);
        if (error != null) return BadRequest(error);

        string docNum;
        try { docNum = _docNums.GenerateNextNumber("LandingCost").DocNo; }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }

        var lc = new LandedCost { DocNum = docNum, Status = "D", CreatedAt = DateTime.UtcNow, InActive = false };
        Apply(lc, dto);
        await InheritFromBase(lc);
        lc.BaseDocs  = dto.GoodsReceiptPOIds.Distinct().Select(gid => new LandedCostBaseDoc { GoodsReceiptPOId = gid }).ToList();
        lc.CostLines = await CostLinesFrom(dto, lc.ExchangeRate);
        var (items, _) = await BuildItemsAsync(dto.GoodsReceiptPOIds.Distinct().ToList(), lc.CostLines.ToList(), dto.ExcludedReceiptLineIds.ToHashSet(), CustomsOf(lc, dto.ItemOverrides));
        lc.Items = items;
        lc.Total = lc.CostLines.Sum(c => c.Amount) + items.Sum(i => i.CustomsValue);

        _db.Set<LandedCost>().Add(lc);
        await _db.SaveChangesAsync();

        var created = await Load(lc.Id);
        return CreatedAtAction(nameof(GetById), new { id = lc.Id }, await Describe(created!, created!.Items.ToList(), Array.Empty<string>()));
    }

    // ── PUT /LandingCost/{id} ────────────────────────────────────
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] LandedCostRequest dto)
    {
        var lc = await Load(id);
        if (lc == null) return NotFound();
        if (lc.Status != "D") return BadRequest("Only a Draft Landed Cost can be edited.");

        var error = await ValidateAsync(dto, requireBroker: true, currentId: id);
        if (error != null) return BadRequest(error);

        Apply(lc, dto);
        await InheritFromBase(lc);
        lc.UpdatedAt = DateTime.UtcNow;

        _db.RemoveRange(lc.BaseDocs);
        _db.RemoveRange(lc.CostLines);
        _db.RemoveRange(lc.Items);
        lc.BaseDocs  = dto.GoodsReceiptPOIds.Distinct().Select(gid => new LandedCostBaseDoc { GoodsReceiptPOId = gid }).ToList();
        lc.CostLines = await CostLinesFrom(dto, lc.ExchangeRate);
        var (items, _) = await BuildItemsAsync(dto.GoodsReceiptPOIds.Distinct().ToList(), lc.CostLines.ToList(), dto.ExcludedReceiptLineIds.ToHashSet(), CustomsOf(lc, dto.ItemOverrides));
        lc.Items = items;
        lc.Total = lc.CostLines.Sum(c => c.Amount) + items.Sum(i => i.CustomsValue);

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

        var files = await _db.Set<LandedCostAttachment>().Where(a => a.LandedCostId == id).Select(a => a.FilePath).ToListAsync();
        foreach (var path in files) _storage.Delete(path);

        _db.Set<LandedCost>().Remove(lc);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // ══════════════════════════════════════════════════════════════
    // POST — allocate, revalue stock, journal, close receipts, bill the broker
    // ══════════════════════════════════════════════════════════════

    // ── POST /LandingCost/{id}/Post ──────────────────────────────
    [HttpPost("{id:int}/Post")]
    public async Task<IActionResult> Post(int id, [FromBody] LandedCostPostRequest? body = null)
    {
        var lc = await Load(id);
        if (lc == null) return NotFound();
        if (lc.Status != "D") return BadRequest("Only a Draft Landed Cost can be posted.");

        if (body?.BillItemId is not int billItemId || billItemId <= 0)
            return BadRequest("Choose the service item to bill the broker with (for example \"Delivery service\").");
        var billItem = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(x => x.Id == billItemId);
        if (billItem == null) return BadRequest($"Item {billItemId} not found.");
        if (PurchaseLineAccounts.IsStocked(billItem))
            return BadRequest($"{billItem.ItemCode} is a stock item. Bill landed costs with a service or non-stock item.");
        if (!lc.BaseDocs.Any()) return BadRequest("Add at least one Goods Receipt PO to allocate costs against.");

        var totalCost = lc.CostLines.Sum(c => c.Amount);

        // A correction posts only the difference from the earlier landed cost's final amounts.
        LandedCost? earlier = null;
        if (lc.BaseLandedCostId is int baseId)
        {
            earlier = await Load(baseId);
            if (earlier == null) return BadRequest("The landed cost this one corrects no longer exists.");
            if (earlier.Status != "O") return BadRequest($"{earlier.DocNum} is not open: it was already corrected by a later landed cost.");
            if (earlier.Items.Count == 0) return BadRequest($"{earlier.DocNum} has no item rows to compare against, so it can't be corrected. Post a new landed cost for the difference instead.");
        }
        var baseRows  = earlier?.Items.ToDictionary(i => i.GoodsReceiptPOLineId) ?? new Dictionary<int, LandedCostItem>();
        var baseCost  = earlier?.CostLines.Sum(c => c.Amount) ?? 0m;

        var closed = earlier != null ? new List<string>() : lc.BaseDocs.Where(b => b.GoodsReceiptPO.LandedCostClosed).Select(b => b.GoodsReceiptPO.DocNum).ToList();
        if (closed.Count > 0)
            return BadRequest($"{string.Join(", ", closed)} {(closed.Count == 1 ? "is" : "are")} closed for landed costs: another landed cost already charged {(closed.Count == 1 ? "it" : "them")}. Open {(closed.Count == 1 ? "it" : "them")} for landed costs first if these costs are extra.");

        // Rebuild the rows from the receipts as they are now, keeping the user's Expenditure switches.
        var excluded = lc.Items.Where(i => !i.Allocate).Select(i => i.GoodsReceiptPOLineId).ToHashSet();
        var overrides = lc.Items.Select(i => new LandedCostItemOverride
        {
            GoodsReceiptPOLineId = i.GoodsReceiptPOLineId, CustomsRate = i.CustomsRateSet ? i.CustomsRate : null, ReleaseNo = i.ReleaseNo,
        }).ToList();
        var (rows, problems) = await BuildItemsAsync(lc.BaseDocs.Select(b => b.GoodsReceiptPOId).ToList(), lc.CostLines.ToList(), excluded, CustomsOf(lc, overrides));
        if (problems.Count > 0) return BadRequest(string.Join("\n", problems));
        if (rows.Count == 0) return BadRequest("The selected Goods Receipt PO(s) have no stock lines to allocate against.");

        var totalCustoms = rows.Sum(r => r.CustomsValue);
        var baseCustoms  = earlier?.Items.Sum(i => i.CustomsValue) ?? 0m;
        if (earlier == null && totalCost + totalCustoms <= 0) return BadRequest("Add at least one cost line, or customs, greater than zero.");
        var affects = lc.CustomsAffectsInventory;
        // The change on each row: everything for a new landed cost, the difference for a correction.
        decimal CostChange(LandedCostItem r)    => r.AllocatedCost - (baseRows.TryGetValue(r.GoodsReceiptPOLineId, out var b) ? b.AllocatedCost : 0m);
        decimal CustomsChange(LandedCostItem r) => r.CustomsValue  - (baseRows.TryGetValue(r.GoodsReceiptPOLineId, out var b) ? b.CustomsValue  : 0m);
        // What each row adds to item cost: its landed costs, plus its customs when customs affect inventory.
        decimal Capitalized(LandedCostItem r) => CostChange(r) + (affects ? CustomsChange(r) : 0m);
        if (earlier != null && rows.All(r => CostChange(r) == 0 && CustomsChange(r) == 0)
            && lc.CostLines.GroupBy(c => c.CostType).All(g => g.Sum(c => c.Amount) == earlier.CostLines.Where(c => c.CostType == g.Key).Sum(c => c.Amount))
            && earlier.CostLines.All(c => lc.CostLines.Any(x => x.CostType == c.CostType)))
            return BadRequest($"Nothing changed from {earlier.DocNum}: change an amount before posting the correction.");

        var amountToBalance = totalCost - rows.Sum(r => r.AllocatedCost);
        if (amountToBalance != 0)
            return BadRequest($"Amount to Balance is {amountToBalance:N2}: the items don't take the whole {totalCost:N2}. Recalculate before posting.");

        var charged = rows.Where(r => Capitalized(r) != 0).ToList();
        var items = await _db.Set<ItemsMaster>().Where(i => charged.Select(r => r.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var notAverage = charged.Where(r => Valuation.Of(items[r.ItemId].ValuationMethod) != Valuation.MovingAverage)
                                .Select(r => r.ItemCode).Distinct().ToList();
        if (notAverage.Count > 0)
            return BadRequest($"Landed costs can only be applied to moving-average items; {string.Join(", ", notAverage)} {(notAverage.Count == 1 ? "uses" : "use")} standard or FIFO costing.");

        var gl = await _db.Set<GLAccountDetermination>().FirstOrDefaultAsync();
        if (gl == null) return BadRequest("GL Account Determination (KGLD) not configured.");
        var dutyGroups = await DutyGroupsAsync();

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var postingDate = lc.PostingDate ?? lc.DocDate ?? DateTime.UtcNow;
            var inventoryParts = new List<(string ItemCode, decimal Amount)>();
            decimal expensed = 0;

            // Per item: the share of its cost that belongs to units still on hand raises its moving average
            // (spread over everything on hand, as the average is item-wide); units of the receipt already sold
            // left stock at the old cost, so their share goes to Price Difference.
            foreach (var group in charged.GroupBy(r => r.ItemId))
            {
                var item       = items[group.Key];
                var allocated  = group.Sum(r => Capitalized(r));
                var receiptQty = group.Sum(r => r.Quantity);
                var stock      = await _db.Set<InventoryBalance>().Where(b => b.ItemsCode == item.ItemCode).ToListAsync();
                var onHand     = stock.Sum(b => b.Balance);
                var inStock    = Math.Clamp(onHand, 0m, receiptQty);
                var toStock    = receiptQty > 0 ? Math.Round(allocated * inStock / receiptQty, 2) : 0m;
                var toExpense  = allocated - toStock;

                if (toStock != 0 && onHand > 0)
                {
                    var oldCost = item.ItemCost;
                    var delta   = toStock / onHand;
                    if (oldCost + delta < 0)
                        throw new InvalidOperationException($"Lowering {item.ItemCode}'s cost by {-toStock:N2} would make it negative.");
                    item.ItemCost  = oldCost + delta;
                    item.UpdatedAt = DateTime.UtcNow;

                    // Zero-quantity stock ledger rows, one per warehouse holding it, so the ledger's value moves too.
                    foreach (var b in stock.Where(b => b.Balance != 0))
                    {
                        _db.Set<StockLedger>().Add(new StockLedger
                        {
                            ItemCode = item.ItemCode, WhsCode = b.WhsCode, PostingDate = postingDate,
                            TransType = "Landed Cost", BaseDocType = "LandedCost", BaseDocEntry = lc.Id, BaseDocNum = lc.DocNum,
                            CardCode = lc.Vendor?.Code, CardName = lc.Vendor?.CardName,
                            InQty = 0, OutQty = 0, UnitCost = item.ItemCost,
                            TransValue = Math.Round(b.Balance * delta, 4), QtyBalance = b.Balance,
                            ValueBalance = b.Balance * item.ItemCost,
                            CreatedAt = DateTime.UtcNow, InActive = false,
                        });
                    }
                }
                else
                {
                    toExpense = allocated;   // nothing on hand to carry it
                    toStock   = 0;
                }

                inventoryParts.Add((item.ItemCode, toStock));
                expensed += toExpense;

                // Show the split on the rows, in proportion to each row's allocation.
                var list = group.ToList();
                decimal givenStock = 0;
                for (var i = 0; i < list.Count; i++)
                {
                    var r = list[i];
                    var share = i == list.Count - 1 ? toStock - givenStock
                        : (allocated != 0 ? Math.Round(toStock * Capitalized(r) / allocated, 2) : 0m);
                    givenStock += share;
                    r.InventoryValue = share;
                    r.ExpensedValue  = Capitalized(r) - share;
                    r.NewItemCost    = item.ItemCost;
                }
            }
            foreach (var r in rows.Where(r => Capitalized(r) == 0))
            {
                var item = items.GetValueOrDefault(r.ItemId) ?? await _db.Set<ItemsMaster>().FirstOrDefaultAsync(x => x.Id == r.ItemId);
                if (item != null) r.NewItemCost = item.ItemCost;
            }

            // Customs that don't affect inventory go to each duty group's customs expense account.
            var expenses = new List<(string Account, decimal Amount)>();
            if (!affects)
            {
                foreach (var g in rows.Where(r => CustomsChange(r) != 0).GroupBy(r => r.CustomsGroup ?? ""))
                {
                    var account = dutyGroups.GetValueOrDefault(g.Key)?.CustomsExpenseAccount ?? gl.PurchaseExpense;
                    if (string.IsNullOrWhiteSpace(account))
                        throw new InvalidOperationException($"Customs don't affect inventory, but duty group '{g.Key}' has no customs expense account and Purchase Expense is not set in GL Account Determination (KGLD).");
                    expenses.Add((account!, g.Sum(r => CustomsChange(r))));
                }
                foreach (var r in rows) r.ExpensedValue += CustomsChange(r);
            }

            // Cr each allocation account: the cost lines and customs (for a correction, their change).
            var credits = lc.CostLines.Select(c => (_journalService.AllocationAccountOf(c.CostType, gl), c.Amount)).ToList();
            if (earlier != null)
                credits.AddRange(earlier.CostLines.Select(c => (_journalService.AllocationAccountOf(c.CostType, gl), -c.Amount)));
            credits.AddRange(CustomsCredits(rows.Select(r => (r.CustomsGroup, CustomsChange(r))), dutyGroups, gl));
            // A correction whose changes cancel out bills the broker nothing: its allocation accounts stay as they are.
            var billNet = (totalCost - baseCost) + (totalCustoms - baseCustoms);
            if (earlier != null && billNet == 0) credits.Clear();
            var broker = await _db.Set<BPEntity>().FirstAsync(x => x.Id == lc.VendorId);
            var je = _journalService.CreateJournalEntry(lc, broker, new LandedCostPosting(inventoryParts, expensed, credits, expenses));

            _db.RemoveRange(lc.Items);
            lc.Items = rows;
            lc.Status    = "O";
            lc.CustomsTotal = totalCustoms;
            lc.Total     = totalCost + totalCustoms;
            lc.UpdatedAt = DateTime.UtcNow;
            foreach (var b in lc.BaseDocs) { b.GoodsReceiptPO.LandedCostClosed = true; b.GoodsReceiptPO.UpdatedAt = DateTime.UtcNow; }
            if (earlier != null) { earlier.Status = "C"; earlier.UpdatedAt = DateTime.UtcNow; }

            var priced = await UpdatePriceListAsync(lc, rows);

            await _db.SaveChangesAsync();
            lc.JournalEntryId = je.Id;

            // The broker's bill: an A/P invoice for what it adds, or a credit memo when a correction lowers it.
            string billText;
            int? invoiceId = null; string? invoiceNo = null;
            if (billNet > 0)
            {
                var invoice = await BillBrokerAsync(lc, broker, billItem, LandedCostBilling.Parts(_db, gl, lc.Id));
                lc.ApInvoiceId = invoiceId = invoice.Id; invoiceNo = invoice.DocNum;
                billText = $"billed to {broker.CardName} on {invoice.DocNum}";
            }
            else if (billNet < 0)
            {
                var memo = await CreditBrokerAsync(lc, broker, billItem, LandedCostBilling.Parts(_db, gl, lc.Id));
                lc.ApCreditNoteId = memo.Id;
                billText = $"credited to {broker.CardName} on {memo.DocNum}";
            }
            else billText = "nothing to bill: the changes cancel out";
            await _db.SaveChangesAsync();

            await tx.CommitAsync();

            var posted = await Load(lc.Id);
            return Ok(new
            {
                message         = $"Landed cost posted (journal entry {je.JrnlNo}), {billText}" +
                                  (earlier != null ? $"; {earlier.DocNum} is closed" : "") +
                                  (priced != null ? $"; {priced} updated" : "") + ".",
                journalEntryId  = je.Id,
                journalEntryNo  = je.JrnlNo,
                apInvoiceId     = invoiceId,
                apInvoiceDocNum = invoiceNo,
                apCreditNoteId  = lc.ApCreditNoteId,
                document        = await Describe(posted!, posted!.Items.ToList(), Array.Empty<string>()),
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

    // The broker's bill: an Open A/P Invoice, one service line per cost type and per duty group's customs,
    // each pointing back at the landed cost (BaseType "LandedCost"). Its journal entry debits each allocation
    // account (what the landed cost credited) against Accounts Payable, and it moves no stock. For a
    // correction the lines are the changes (a decrease is a negative line).
    private async Task<APInvoice.APInvoice> BillBrokerAsync(LandedCost lc, BPEntity broker, ItemsMaster billItem, List<LandedCostBilling.Part> parts)
    {
        var date = lc.PostingDate ?? lc.DocDate ?? DateTime.UtcNow;
        var invoice = new APInvoice.APInvoice
        {
            DocNum      = _docNums.GenerateNextNumber("ApInvoice").DocNo,
            VendorId    = broker.Id,
            PostingDate = date,
            DueDate     = lc.DueDate ?? date,
            Status      = "O",
            Type        = "Service",
            Total       = parts.Sum(p => p.Amount),
            Remarks     = BillRemarks(lc),
            CreatedAt   = DateTime.UtcNow,
        };
        foreach (var (amount, text) in BillLines(lc, parts, 1m))
        {
            invoice.Items.Add(new APInvoiceLine
            {
                ItemId = billItem.Id, ItemCode = billItem.ItemCode, ItemName = billItem.ItemName,
                Quantity = 1, Price = amount, Total = amount,
                BaseEntry = lc.Id, BaseType = APInvoiceJournalService.LandedCostBaseType, DocCurrency = LocalCurrency,
                FreeText = Clip(text, 254), CreatedAt = DateTime.UtcNow,
            });
        }

        _db.Set<APInvoice.APInvoice>().Add(invoice);
        await _db.SaveChangesAsync();

        var je = _invoiceJournal.CreateJournalEntry(invoice, broker);
        je.BaseDocEntry = invoice.Id;
        await _db.SaveChangesAsync();
        return invoice;
    }

    // A correction that lowers the costs: an A/P Credit Memo to the broker, one line per change (a
    // decrease is a positive line). Its journal entry debits Accounts Payable and credits each allocation account.
    private async Task<APCreditNote.APCreditNote> CreditBrokerAsync(LandedCost lc, BPEntity broker, ItemsMaster billItem, List<LandedCostBilling.Part> parts)
    {
        var date = lc.PostingDate ?? lc.DocDate ?? DateTime.UtcNow;
        var memo = new APCreditNote.APCreditNote
        {
            DocNum      = _docNums.GenerateNextNumber("ApCreditNote").DocNo,
            VendorId    = broker.Id,
            PostingDate = date,
            DueDate     = lc.DueDate ?? date,
            Status      = "O",
            Type        = "Service",
            Total       = -parts.Sum(p => p.Amount),
            Remarks     = BillRemarks(lc),
            CreatedAt   = DateTime.UtcNow,
        };
        foreach (var (amount, text) in BillLines(lc, parts, -1m))
        {
            memo.Items.Add(new APCreditNoteLine
            {
                ItemId = billItem.Id, ItemCode = billItem.ItemCode, ItemName = billItem.ItemName,
                Quantity = 1, Price = amount, Total = amount,
                BaseEntry = lc.Id, BaseType = APInvoiceJournalService.LandedCostBaseType, DocCurrency = LocalCurrency,
                FreeText = Clip(text, 254), CreatedAt = DateTime.UtcNow,
            });
        }

        _db.Set<APCreditNote.APCreditNote>().Add(memo);
        await _db.SaveChangesAsync();

        var je = _creditJournal.CreateJournalEntry(memo, broker, new Dictionary<APCreditNoteLine, decimal>());
        je.BaseDocEntry = memo.Id;
        await _db.SaveChangesAsync();
        return memo;
    }

    private string BillRemarks(LandedCost lc)
    {
        var refs = new[]
        {
            lc.BaseLandedCostId is int b ? $"corrects {_db.Set<LandedCost>().Where(x => x.Id == b).Select(x => x.DocNum).FirstOrDefault()}" : null,
            string.IsNullOrWhiteSpace(lc.FileNo) ? null : $"File No. {lc.FileNo}",
            string.IsNullOrWhiteSpace(lc.BillOfLadingNo) ? null : $"B/L {lc.BillOfLadingNo}",
            string.IsNullOrWhiteSpace(lc.Reference) ? null : $"Ref. {lc.Reference}",
            lc.Currency != LocalCurrency ? $"{lc.Currency} @ {lc.ExchangeRate:0.######}" : null,
            string.IsNullOrWhiteSpace(lc.Remarks) ? null : lc.Remarks,
        }.Where(x => x != null);
        return Clip(string.Join(" · ", new[] { $"Landed Cost {lc.DocNum}" }.Concat(refs!)), 500);
    }

    // The bill's lines (positive amounts; sign = 1 for an invoice, −1 for a credit memo): one per part, or —
    // when a correction both raises and lowers costs — one line for the net, naming each change. The journal
    // entry still posts each part to its own allocation account.
    private static List<(decimal Amount, string Text)> BillLines(LandedCost lc, List<LandedCostBilling.Part> parts, decimal sign)
    {
        if (parts.All(p => p.Amount * sign > 0))
            return parts.Select(p => (p.Amount * sign, BillLineText(lc, p))).ToList();
        var changes = string.Join(", ", parts.Select(p => $"{(p.Kind == "Customs" ? "Customs" + (p.Label.Length > 0 ? $" {p.Label}" : "") : p.Label)} {(p.Amount > 0 ? "+" : "−")}{Math.Abs(p.Amount):N2}"));
        return new() { (parts.Sum(p => p.Amount) * sign, $"Landed cost difference for {lc.DocNum}: {changes}") };
    }

    private static string BillLineText(LandedCost lc, LandedCostBilling.Part part)
    {
        var change = lc.BaseLandedCostId != null ? (part.Amount > 0 ? " increase" : " decrease") : "";
        if (part.Kind == "Customs")
        {
            var releases = lc.Items.Where(i => (i.CustomsGroup ?? "") == part.Label).Select(i => i.ReleaseNo)
                .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            return $"Customs{(part.Label.Length > 0 ? $" ({part.Label})" : "")}{change} for Landed Cost {lc.DocNum}"
                   + (releases.Count > 0 ? $" (release {string.Join(", ", releases)})" : "");
        }
        var fc = lc.Currency != LocalCurrency
            ? lc.CostLines.Where(c => c.CostType == part.Label).Sum(c => c.AmountFC) : 0m;
        var remarks = string.Join("; ", lc.CostLines.Where(c => c.CostType == part.Label && !string.IsNullOrWhiteSpace(c.Remarks)).Select(c => c.Remarks));
        return $"{part.Label}{change} for Landed Cost {lc.DocNum}"
               + (fc != 0 && lc.BaseLandedCostId == null ? $" ({lc.Currency} {fc:N2})" : "")
               + (remarks.Length > 0 ? $": {remarks}" : "");
    }

    // Sets each item's price in the landed cost's price list to its warehouse price (quantity-weighted over
    // its rows), in the price list's currency. Returns the price list's name, or null when none is chosen.
    private async Task<string?> UpdatePriceListAsync(LandedCost lc, List<LandedCostItem> rows)
    {
        if (lc.PriceListId is not int plId) return null;
        var list = await _db.Set<PriceList>().FirstOrDefaultAsync(p => p.Id == plId)
                   ?? throw new InvalidOperationException("The price list chosen on this landed cost no longer exists.");
        var cur = string.IsNullOrWhiteSpace(list.PrimaryCurrency) ? LocalCurrency : list.PrimaryCurrency.Trim().ToUpperInvariant();
        decimal factor = cur == LocalCurrency ? 1m
            : cur == lc.Currency && lc.ExchangeRate > 0 ? 1m / lc.ExchangeRate
            : throw new InvalidOperationException($"Price list {list.Name} is in {cur}; it must be in {LocalCurrency} or the landed cost's currency.");

        foreach (var g in rows.Where(r => r.Quantity > 0).GroupBy(r => r.ItemCode))
        {
            var price = Math.Round(g.Sum(r => r.WhsPrice * r.Quantity) / g.Sum(r => r.Quantity) * factor, 4);
            var existing = await _db.Set<ItemPrice>().FirstOrDefaultAsync(p => p.PriceListId == plId && p.ItemCode == g.Key);
            if (existing != null) { existing.UnitPrice = price; existing.UpdatedAt = DateTime.UtcNow; }
            else _db.Set<ItemPrice>().Add(new ItemPrice { PriceListId = plId, ItemCode = g.Key, UnitPrice = price, CreatedAt = DateTime.UtcNow });
        }
        return $"price list {list.Name}";
    }

    // ══════════════════════════════════════════════════════════════
    // ATTACHMENTS
    // ══════════════════════════════════════════════════════════════

    // ── POST /LandingCost/{id}/Attachments ───────────────────────
    [HttpPost("{id:int}/Attachments")]
    [RequestSizeLimit(50 * 1024 * 1024)]
    public async Task<IActionResult> UploadAttachments(int id, [FromForm] List<IFormFile> files)
    {
        if (await _db.Set<LandedCost>().FindAsync(id) == null) return NotFound();
        if (files == null || files.Count == 0) return BadRequest("No files were uploaded");

        var saved = new List<LandedCostAttachment>();
        foreach (var file in files)
        {
            if (file.Length == 0) continue;
            var safeName   = Path.GetFileName(file.FileName);
            var storedPath = $"LandedCost/{id}/{Guid.NewGuid():N}{Path.GetExtension(safeName)}";
            await using (var stream = file.OpenReadStream())
                await _storage.SaveAsync(storedPath, stream);

            var a = new LandedCostAttachment
            {
                LandedCostId = id, FileName = safeName, FilePath = storedPath, FileSize = file.Length,
                ContentType = file.ContentType, UploadedDate = DateTime.UtcNow, CreatedAt = DateTime.UtcNow,
            };
            _db.Set<LandedCostAttachment>().Add(a);
            saved.Add(a);
        }
        if (saved.Count == 0) return BadRequest("All uploaded files were empty");

        await _db.SaveChangesAsync();
        return Ok(saved.Select(AttachmentOf).ToList());
    }

    // ── GET /LandingCost/{id}/Attachments/{attachmentId} ─────────
    [HttpGet("{id:int}/Attachments/{attachmentId:int}")]
    public async Task<IActionResult> DownloadAttachment(int id, int attachmentId)
    {
        var a = await _db.Set<LandedCostAttachment>().FirstOrDefaultAsync(x => x.Id == attachmentId && x.LandedCostId == id);
        if (a == null) return NotFound();
        var bytes = await _storage.ReadAsync(a.FilePath);
        if (bytes == null) return NotFound("The stored file is missing from storage");
        return File(bytes, a.ContentType ?? "application/octet-stream", a.FileName);
    }

    // ── DELETE /LandingCost/{id}/Attachments/{attachmentId} ──────
    [HttpDelete("{id:int}/Attachments/{attachmentId:int}")]
    public async Task<IActionResult> DeleteAttachment(int id, int attachmentId)
    {
        var a = await _db.Set<LandedCostAttachment>().FirstOrDefaultAsync(x => x.Id == attachmentId && x.LandedCostId == id);
        if (a == null) return NotFound();
        _storage.Delete(a.FilePath);
        _db.Set<LandedCostAttachment>().Remove(a);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // ══════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════

    private static void Apply(LandedCost lc, LandedCostRequest dto)
    {
        lc.PostingDate    = dto.PostingDate;
        lc.DocDate        = dto.DocDate;
        lc.DueDate        = dto.DueDate;
        lc.VendorId       = dto.VendorId;
        lc.Remarks        = Trim(dto.Remarks, 500);
        lc.Reference      = Trim(dto.Reference, 100);
        lc.FileNo         = Trim(dto.FileNo, 100);
        lc.BillOfLadingNo = Trim(dto.BillOfLadingNo, 100);
        lc.TransportType  = Trim(dto.TransportType, 50);
        lc.JournalRemarks = Trim(dto.JournalRemarks, 254);
        lc.Currency        = string.IsNullOrWhiteSpace(dto.Currency) ? LocalCurrency : dto.Currency.Trim().ToUpperInvariant();
        lc.ExchangeRate    = lc.Currency == LocalCurrency ? 1m : Math.Round(dto.ExchangeRate ?? 0m, 6);
        lc.ActualCustomsFC = dto.ActualCustoms is decimal a ? Math.Round(a, 2) : null;
        lc.ActualCustoms   = lc.ActualCustomsFC is decimal fc ? Math.Round(fc * lc.ExchangeRate, 2) : null;
        lc.CustomsAffectsInventory = dto.CustomsAffectsInventory;
        lc.BaseLandedCostId = dto.BaseLandedCostId > 0 ? dto.BaseLandedCostId : null;
        lc.PriceListId      = dto.PriceListId > 0 ? dto.PriceListId : null;
    }

    // A correction keeps the earlier landed cost's broker and Customs Affects Inventory, so the difference is like for like.
    private async Task InheritFromBase(LandedCost lc)
    {
        if (lc.BaseLandedCostId is not int b) return;
        var earlier = await _db.Set<LandedCost>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == b);
        if (earlier == null) return;
        lc.VendorId = earlier.VendorId;
        lc.CustomsAffectsInventory = earlier.CustomsAffectsInventory;
    }

    private record CustomsSettings(decimal? ActualCustoms, bool AffectsInventory, Dictionary<int, LandedCostItemOverride> Overrides);

    private static CustomsSettings CustomsOf(LandedCost lc, IEnumerable<LandedCostItemOverride>? overrides) =>
        new(lc.ActualCustoms, lc.CustomsAffectsInventory,
            (overrides ?? Enumerable.Empty<LandedCostItemOverride>()).GroupBy(o => o.GoodsReceiptPOLineId).ToDictionary(g => g.Key, g => g.Last()));

    // Duty groups by code (upper case) — an item's Duty Group field holds the code; its name is accepted too.
    private async Task<Dictionary<string, DutyGroupEntity>> DutyGroupsAsync()
    {
        var all = await _db.Set<DutyGroupEntity>().ToListAsync();
        var map = new Dictionary<string, DutyGroupEntity>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in all) map[g.Code] = g;
        foreach (var g in all) map.TryAdd(g.Name, g);
        return map;
    }

    // Cr each duty group's customs allocation account (default Inventory Offset / GR/IR) for its customs.
    private static IEnumerable<(string, decimal)> CustomsCredits(IEnumerable<(string? Group, decimal Value)> rows, Dictionary<string, DutyGroupEntity> groups, GLAccountDetermination gl)
    {
        foreach (var g in rows.Where(r => r.Value != 0).GroupBy(r => r.Group ?? ""))
        {
            var account = groups.GetValueOrDefault(g.Key)?.CustomsAllocationAccount ?? gl.InventoryOffset;
            if (string.IsNullOrWhiteSpace(account))
                throw new InvalidOperationException($"Duty group '{g.Key}' has no customs allocation account and Inventory Offset (GR/IR clearing) is not set in GL Account Determination (KGLD).");
            yield return (account!, g.Sum(r => r.Value));
        }
    }

    private static string? Trim(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length <= max ? t : t[..max];
    }

    // Cost lines from the request, each taking its type's Allocation By unless the line names its own.
    private async Task<List<LandedCostLine>> CostLinesFrom(LandedCostRequest dto, decimal rate)
    {
        var names = dto.CostLines.Select(c => c.CostType).Distinct().ToList();
        var types = await _db.Set<CostTypeEntity>().Where(t => names.Contains(t.Name)).ToDictionaryAsync(t => t.Name);
        return dto.CostLines.Select(c => new LandedCostLine
        {
            CostType     = c.CostType,
            AllocationBy = LandedCostAllocation.Canonical(c.AllocationBy)
                           ?? (types.TryGetValue(c.CostType, out var t) ? t.AllocationBy : LandedCostAllocation.CashValue),
            AmountFC     = Math.Round(c.Amount, 2),
            Amount       = Math.Round(c.Amount * rate, 2),
            IncludeForCustoms = c.IncludeForCustoms,
            Remarks      = Trim(c.Remarks, 500),
            CreatedAt    = DateTime.UtcNow,
        }).ToList();
    }

    // The Items rows: every stock line of the receipts, with its share of the costs.
    private async Task<(List<LandedCostItem> Rows, List<string> Problems)> BuildItemsAsync(
        List<int> receiptIds, List<LandedCostLine> costs, HashSet<int> excludedLineIds, CustomsSettings customs)
    {
        var dutyGroups = await DutyGroupsAsync();
        var unknownGroups = new List<string>();
        var receipts = await _db.Set<GoodsReceiptPOEntity>()
            .Include(g => g.Lines).ThenInclude(l => l.Item)
            .Where(g => receiptIds.Contains(g.Id))
            .ToListAsync();

        string? whs = null;
        try { whs = await new InventoryPostingService(_db).GetDefaultWarehouseCodeAsync(); }
        catch (InvalidOperationException) { }

        var rows = new List<LandedCostItem>();
        foreach (var g in receipts.OrderBy(g => receiptIds.IndexOf(g.Id)))
        foreach (var l in g.Lines.OrderBy(l => l.LineNum).ThenBy(l => l.Id))
        {
            if (l.Item == null || !PurchaseLineAccounts.IsStocked(l.Item) || l.Quantity <= 0) continue;
            var value = Math.Max(0m, PurchaseLineCost.LineValue(l.Quantity, l.Price, l.Total));
            var ov = customs.Overrides.GetValueOrDefault(l.Id);
            var groupKey = string.IsNullOrWhiteSpace(l.Item.DutyGroup) ? null : l.Item.DutyGroup.Trim();
            var group = groupKey != null ? dutyGroups.GetValueOrDefault(groupKey) : null;
            if (groupKey != null && group == null && ov?.CustomsRate == null) unknownGroups.Add($"{l.Item.ItemCode} ({groupKey})");
            rows.Add(new LandedCostItem
            {
                CustomsGroup = group?.Code ?? groupKey,
                CustomsRate = ov?.CustomsRate ?? group?.DutyRate ?? 0m,
                CustomsRateSet = ov?.CustomsRate != null,
                ReleaseNo = string.IsNullOrWhiteSpace(ov?.ReleaseNo) ? null : ov!.ReleaseNo!.Trim()[..Math.Min(50, ov.ReleaseNo.Trim().Length)],
                GoodsReceiptPOId = g.Id, GoodsReceiptPOLineId = l.Id, ItemId = l.ItemId,
                ItemCode = l.ItemCode ?? l.Item.ItemCode, ItemName = l.ItemName ?? l.Item.ItemName, WhsCode = whs,
                Quantity = l.Quantity, BasePrice = Math.Round(value / l.Quantity, 6), BaseValue = value,
                Weight = l.Quantity * l.Item.PurchaseWeight, Volume = l.Quantity * l.Item.PurchaseVolume,
                Allocate = !excludedLineIds.Contains(l.Id), CreatedAt = DateTime.UtcNow,
            });
        }

        var problems = new List<string>();
        if (rows.Count == 0)
        {
            if (receiptIds.Count > 0) problems.Add("The selected Goods Receipt PO(s) have no stock lines to allocate against.");
            return (rows, problems);
        }

        // Customs first: "cash value after customs" allocation needs each row's customs.
        var duty = CustomsCalculator.Calculate(
            rows.Select(r => new CustomsRow(r.Quantity, r.BaseValue, r.CustomsRate)).ToList(),
            costs.Where(c => c.IncludeForCustoms).Sum(c => c.Amount),
            customs.ActualCustoms);
        for (var i = 0; i < rows.Count; i++)
        {
            rows[i].FobAndIncluded   = duty[i].FobAndIncluded;
            rows[i].ProjectedCustoms = duty[i].Projected;
            rows[i].CustomsValue     = duty[i].Value;
        }
        if (customs.ActualCustoms is decimal actual && actual < 0) problems.Add("Actual customs can't be negative.");
        if (unknownGroups.Count > 0 && (rows.Sum(r => r.ProjectedCustoms) > 0 || (customs.ActualCustoms ?? 0) > 0))
            problems.Add($"Duty group not set up for {string.Join(", ", unknownGroups.Distinct())}: add it under Duty Groups, or type a customs rate on the row.");

        var (results, allocProblems) = LandedCostAllocator.Allocate(
            rows.Select(r => new AllocationRow(r.Quantity, r.BaseValue, r.Weight, r.Volume, r.Allocate, r.CustomsValue)).ToList(),
            costs.Select(c => new AllocationCost(c.CostType, c.Amount, c.AllocationBy)).ToList());
        problems.AddRange(allocProblems);

        for (var i = 0; i < rows.Count; i++)
        {
            rows[i].AllocatedCost = results[i].AllocatedCost;
            rows[i].Expenditure   = results[i].Expenditure;
            var customsPerUnit    = customs.AffectsInventory && rows[i].Quantity > 0 ? Math.Round(rows[i].CustomsValue / rows[i].Quantity, 6) : 0m;
            rows[i].WhsPrice      = rows[i].BasePrice + results[i].Expenditure + customsPerUnit;
        }

        var notAverage = rows.Where(r => (r.Allocate || (customs.AffectsInventory && r.CustomsValue != 0)) && Valuation.Of(receipts.SelectMany(g => g.Lines).First(l => l.Id == r.GoodsReceiptPOLineId).Item.ValuationMethod) != Valuation.MovingAverage)
                             .Select(r => r.ItemCode).Distinct().ToList();
        if (notAverage.Count > 0)
            problems.Add($"Landed costs can only be applied to moving-average items; {string.Join(", ", notAverage)} {(notAverage.Count == 1 ? "uses" : "use")} standard or FIFO costing. Switch Expenditure off for {(notAverage.Count == 1 ? "it" : "them")}.");

        return (rows, problems);
    }

    private async Task<LandedCostResponse> Describe(LandedCost lc, List<LandedCostItem> items, IEnumerable<string> problems)
    {
        var resp = Summary(lc);

        var receiptIds = lc.BaseDocs.Select(b => b.GoodsReceiptPOId).ToList();
        var receipts = await _db.Set<GoodsReceiptPOEntity>().Include(g => g.Vendor)
            .Where(g => receiptIds.Contains(g.Id)).ToListAsync();

        resp.BaseDocs = receipts.Select(g => new LandedCostBaseDocResponse
        {
            Id = lc.BaseDocs.FirstOrDefault(b => b.GoodsReceiptPOId == g.Id)?.Id ?? 0,
            GoodsReceiptPOId = g.Id, DocNum = g.DocNum, Total = g.Total, VendorName = g.Vendor?.CardName,
        }).ToList();

        resp.Vendors = receipts.Where(g => g.Vendor != null).GroupBy(g => g.VendorId)
            .Select(x => new LandedCostVendorResponse { VendorId = x.Key, VendorCode = x.First().Vendor.Code, VendorName = x.First().Vendor.CardName })
            .ToList();

        var docNums = receipts.ToDictionary(g => g.Id, g => g.DocNum);
        resp.Items = items.Select(i => new LandedCostItemResponse
        {
            Id = i.Id, GoodsReceiptPOId = i.GoodsReceiptPOId, GoodsReceiptPODocNum = docNums.GetValueOrDefault(i.GoodsReceiptPOId),
            GoodsReceiptPOLineId = i.GoodsReceiptPOLineId, ItemId = i.ItemId, ItemCode = i.ItemCode, ItemName = i.ItemName,
            WhsCode = i.WhsCode, Quantity = i.Quantity, BasePrice = i.BasePrice, BaseValue = i.BaseValue,
            Weight = i.Weight, Volume = i.Volume, Allocate = i.Allocate, AllocatedCost = i.AllocatedCost,
            Expenditure = i.Expenditure, WhsPrice = i.WhsPrice, Total = Math.Round(i.WhsPrice * i.Quantity, 2),
            InventoryValue = i.InventoryValue, ExpensedValue = i.ExpensedValue, NewItemCost = i.NewItemCost,
            CustomsGroup = i.CustomsGroup, CustomsRate = i.CustomsRate, CustomsRateSet = i.CustomsRateSet,
            FobAndIncluded = i.FobAndIncluded, ProjectedCustoms = i.ProjectedCustoms, CustomsValue = i.CustomsValue,
            ReleaseNo = i.ReleaseNo, TotalCosts = i.AllocatedCost + i.CustomsValue,
        }).ToList();

        resp.GoodsValue      = items.Sum(i => i.BaseValue);
        resp.TotalFreight    = items.Sum(i => i.AllocatedCost);
        resp.AmountToBalance = lc.CostLines.Sum(c => c.Amount) - resp.TotalFreight;
        resp.ActualCustoms           = lc.ActualCustoms;
        resp.CustomsAffectsInventory = lc.CustomsAffectsInventory;
        resp.ProjectedCustoms        = items.Sum(i => i.ProjectedCustoms);
        resp.CustomsTotal            = items.Sum(i => i.CustomsValue);
        resp.TotalCosts              = resp.TotalFreight + resp.CustomsTotal;
        foreach (var c in resp.CostLines) c.Factor = LandedCostAllocator.Factor(c.Amount, resp.GoodsValue);

        resp.Problems = problems.ToList();
        if (lc.Status == "D" && items.Count == 0 && lc.BaseDocs.Any() && resp.Problems.Count == 0)
            resp.Problems.Add("Recalculate to see how the costs split over the items.");

        if (lc.JournalEntryId is int jeId)
            resp.JournalEntryNo = await _db.Set<JournalEntry>().Where(j => j.Id == jeId).Select(j => j.JrnlNo).FirstOrDefaultAsync();
        if (lc.ApInvoiceId is int apId)
            resp.ApInvoiceDocNum = await _db.Set<APInvoice.APInvoice>().Where(a => a.Id == apId).Select(a => a.DocNum).FirstOrDefaultAsync();

        resp.TotalFC = lc.CostLines.Sum(c => c.AmountFC)
                       + (lc.ActualCustomsFC ?? (lc.ExchangeRate > 0 ? Math.Round(resp.CustomsTotal / lc.ExchangeRate, 2) : 0m));

        if (lc.BaseLandedCostId is int baseId)
        {
            var earlier = await _db.Set<LandedCost>().Include(x => x.CostLines).Include(x => x.Items).AsSplitQuery()
                .FirstOrDefaultAsync(x => x.Id == baseId);
            if (earlier != null)
            {
                resp.BaseLandedCostDocNum = earlier.DocNum;
                resp.BaseTotal  = earlier.Total;
                resp.Difference = resp.TotalCosts - earlier.Total;
                var seen = new HashSet<string>();
                foreach (var c in resp.CostLines)
                    c.BaseAmount = seen.Add(c.CostType) ? earlier.CostLines.Where(x => x.CostType == c.CostType).Sum(x => x.Amount) : 0m;
                var baseRows = earlier.Items.ToDictionary(i => i.GoodsReceiptPOLineId);
                foreach (var i in resp.Items)
                    i.BaseTotalCosts = baseRows.TryGetValue(i.GoodsReceiptPOLineId, out var b) ? b.AllocatedCost + b.CustomsValue : 0m;
                var dropped = earlier.CostLines.Where(c => !seen.Contains(c.CostType)).GroupBy(c => c.CostType).ToList();
                if (dropped.Count > 0 && lc.Status == "D")
                    resp.Problems.Add($"Not on this correction (taken back to 0): {string.Join(", ", dropped.Select(g => $"{g.Key} {g.Sum(c => c.Amount):N2}"))}.");
            }
        }
        var later = await _db.Set<LandedCost>().Where(x => x.BaseLandedCostId == lc.Id).OrderByDescending(x => x.Id)
            .Select(x => new { x.Id, x.DocNum }).FirstOrDefaultAsync();
        if (later != null) { resp.CorrectedById = later.Id; resp.CorrectedByDocNum = later.DocNum; }
        if (lc.ApCreditNoteId is int cnId)
            resp.ApCreditNoteDocNum = await _db.Set<APCreditNote.APCreditNote>().Where(a => a.Id == cnId).Select(a => a.DocNum).FirstOrDefaultAsync();
        if (lc.PriceListId is int plId)
            resp.PriceListName = await _db.Set<PriceList>().Where(p => p.Id == plId).Select(p => p.Name).FirstOrDefaultAsync();

        resp.Attachments = lc.Attachments.OrderBy(a => a.Id).Select(AttachmentOf).ToList();
        return resp;
    }

    private static LandedCostResponse Summary(LandedCost lc) => new()
    {
        Id = lc.Id, DocNum = lc.DocNum, PostingDate = lc.PostingDate, DocDate = lc.DocDate, DueDate = lc.DueDate,
        Status = lc.Status, VendorId = lc.VendorId, VendorName = lc.Vendor?.CardName, VendorCode = lc.Vendor?.Code,
        Total = lc.Total, Remarks = lc.Remarks, ActualCustoms = lc.ActualCustoms, CustomsAffectsInventory = lc.CustomsAffectsInventory, Reference = lc.Reference, FileNo = lc.FileNo,
        BillOfLadingNo = lc.BillOfLadingNo, TransportType = lc.TransportType,
        JournalRemarks = lc.JournalRemarks ?? (lc.DocNum.Length > 0 ? LandedCostJournalService.DefaultJournalRemarks(lc.DocNum) : null),
        JournalEntryId = lc.JournalEntryId, ApInvoiceId = lc.ApInvoiceId,
        Currency = lc.Currency, ExchangeRate = lc.ExchangeRate, ActualCustomsFC = lc.ActualCustomsFC,
        BaseLandedCostId = lc.BaseLandedCostId, ApCreditNoteId = lc.ApCreditNoteId, PriceListId = lc.PriceListId,
        CreatedAt = lc.CreatedAt, UpdatedAt = lc.UpdatedAt,
        BaseDocs = lc.BaseDocs.Select(b => new LandedCostBaseDocResponse
        {
            Id = b.Id, GoodsReceiptPOId = b.GoodsReceiptPOId, DocNum = b.GoodsReceiptPO?.DocNum,
            Total = b.GoodsReceiptPO?.Total, VendorName = b.GoodsReceiptPO?.Vendor?.CardName,
        }).ToList(),
        CostLines = lc.CostLines.OrderBy(c => c.Id).Select(c => new LandedCostLineResponse
        {
            Id = c.Id, CostType = c.CostType, AllocationBy = c.AllocationBy, Amount = c.Amount, AmountFC = c.AmountFC, Remarks = c.Remarks,
            IncludeForCustoms = c.IncludeForCustoms,
        }).ToList(),
    };

    private static LandedCostAttachmentResponse AttachmentOf(LandedCostAttachment a) => new()
    {
        Id = a.Id, FileName = a.FileName, FileSize = a.FileSize, ContentType = a.ContentType, UploadedDate = a.UploadedDate,
    };

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];

    private async Task<LandedCost?> Load(int id)
    {
        var lc = await _db.Set<LandedCost>()
            .Include(x => x.Vendor)
            .Include(x => x.BaseDocs).ThenInclude(b => b.GoodsReceiptPO).ThenInclude(g => g.Vendor)
            .Include(x => x.CostLines)
            .Include(x => x.Items)
            .Include(x => x.Attachments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (lc != null) await FillLegacyItemRowsAsync(lc);
        return lc;
    }

    // Landed costs posted before item rows were kept (before Landed Costs Phase 1) have no Items:
    // rebuild them once from their receipts and cost lines, so the document shows its split and a
    // correction compares against what was posted. Those landed costs had no customs, and their
    // whole cost went to the item cost, so that is what the rows record.
    private async Task FillLegacyItemRowsAsync(LandedCost lc)
    {
        if (lc.Status == "D" || lc.Items.Count > 0 || lc.CostLines.Count == 0 || lc.BaseDocs.Count == 0) return;
        var (rows, _) = await BuildItemsAsync(lc.BaseDocs.Select(b => b.GoodsReceiptPOId).ToList(), lc.CostLines.ToList(),
            new HashSet<int>(), new CustomsSettings(0m, lc.CustomsAffectsInventory, new()));
        if (rows.Count == 0) return;
        foreach (var r in rows)
        {
            r.CustomsRate = 0; r.CustomsRateSet = false; r.ProjectedCustoms = 0; r.CustomsValue = 0;
            r.FobAndIncluded = r.BaseValue;
            r.WhsPrice = r.BasePrice + r.Expenditure;
            r.InventoryValue = r.AllocatedCost;
            r.ExpensedValue = 0;
            r.NewItemCost = 0;   // not known: the cost the item had then was not kept
            lc.Items.Add(r);
        }
        await _db.SaveChangesAsync();
    }

    private async Task<string?> ValidateAsync(LandedCostRequest? dto, bool requireBroker, int? currentId)
    {
        if (dto == null) return "Request body is required.";
        if (requireBroker || dto.VendorId > 0)
        {
            if (!await _db.Set<BPEntity>().AnyAsync(x => x.Id == dto.VendorId)) return "Choose the broker (who billed the landed costs).";
        }

        if (dto.GoodsReceiptPOIds == null || !dto.GoodsReceiptPOIds.Any())
            return "At least one Goods Receipt PO is required.";

        var ids = dto.GoodsReceiptPOIds.Distinct().ToList();
        var receipts = await _db.Set<GoodsReceiptPOEntity>().Where(x => ids.Contains(x.Id)).ToListAsync();
        if (receipts.Count != ids.Count) return "One or more Goods Receipt POs were not found.";
        var unposted = receipts.Where(r => r.Status != "O" && r.Status != "C").Select(r => r.DocNum).ToList();
        if (unposted.Count > 0) return $"{string.Join(", ", unposted)} {(unposted.Count == 1 ? "is" : "are")} not posted yet.";
        // Currency
        var cur = string.IsNullOrWhiteSpace(dto.Currency) ? LocalCurrency : dto.Currency.Trim().ToUpperInvariant();
        if (cur.Length != 3 || !cur.All(char.IsLetter)) return "Currency must be a 3-letter code such as CNY.";
        if (cur != LocalCurrency && !(dto.ExchangeRate > 0))
            return $"Enter the exchange rate: how many {LocalCurrency} one {cur} is worth.";

        // Price list
        if (dto.PriceListId > 0)
        {
            var pl = await _db.Set<PriceList>().FirstOrDefaultAsync(p => p.Id == dto.PriceListId);
            if (pl == null) return "The price list was not found.";
            var plCur = string.IsNullOrWhiteSpace(pl.PrimaryCurrency) ? LocalCurrency : pl.PrimaryCurrency.Trim().ToUpperInvariant();
            if (plCur != LocalCurrency && plCur != cur)
                return $"Price list {pl.Name} is in {plCur}; choose one in {LocalCurrency} or {cur}.";
        }

        // A correction of an earlier landed cost: same receipts, and only one open correction at a time.
        bool correction = false;
        if (dto.BaseLandedCostId > 0)
        {
            var earlier = await Load(dto.BaseLandedCostId!.Value);
            if (earlier == null) return "The landed cost to correct was not found.";
            if (earlier.Status == "O" && earlier.Items.Count == 0)
                return $"{earlier.DocNum} has no item rows to compare against (its receipt lines are gone or not stock items), so it can't be corrected. Post a new landed cost for the difference instead.";
            if (earlier.Status != "O")
                return earlier.Status == "D" ? $"{earlier.DocNum} is still a draft: edit it instead."
                                             : $"{earlier.DocNum} was already corrected; base the correction on the latest landed cost.";
            var other = await _db.Set<LandedCost>().Where(x => x.BaseLandedCostId == earlier.Id && x.Id != (currentId ?? 0))
                .Select(x => x.DocNum).FirstOrDefaultAsync();
            if (other != null) return $"{other} already corrects {earlier.DocNum}.";
            var baseIds = earlier.BaseDocs.Select(b => b.GoodsReceiptPOId).OrderBy(x => x).ToList();
            if (!ids.OrderBy(x => x).SequenceEqual(baseIds))
                return $"A correction uses the same Goods Receipt POs as {earlier.DocNum}.";
            correction = true;
        }

        var closed = correction ? new List<string>() : receipts.Where(r => r.LandedCostClosed).Select(r => r.DocNum).ToList();
        if (closed.Count > 0)
            return $"{string.Join(", ", closed)} {(closed.Count == 1 ? "is" : "are")} closed for landed costs. Open {(closed.Count == 1 ? "it" : "them")} for landed costs first if these costs are extra.";

        dto.CostLines ??= new();
        if (dto.ActualCustoms < 0) return "Actual customs can't be negative.";
        foreach (var o in dto.ItemOverrides ?? new())
            if (o.CustomsRate is decimal r && (r < 0 || r > 1000)) return "A row's customs rate must be between 0 and 1000 %.";

        var names = dto.CostLines.Select(c => c.CostType).Distinct().ToList();
        var types = await _db.Set<CostTypeEntity>().Where(t => names.Contains(t.Name)).ToListAsync();
        var kept = currentId is int cid
            ? await _db.Set<LandedCostLine>().Where(l => l.LandedCostId == cid).Select(l => l.CostType).Distinct().ToListAsync()
            : new List<string>();
        foreach (var c in dto.CostLines)
        {
            var type = types.FirstOrDefault(t => t.Name == c.CostType);
            if (type == null) return $"Cost type '{c.CostType}' is not set up. Add it under Administration › Set Up › Purchasing › Landed Costs.";
            if (!type.Active && !kept.Contains(c.CostType)) return $"Cost type '{c.CostType}' is inactive.";
            if (c.Amount <= 0) return "Each cost line's amount must be greater than zero.";
            if (!string.IsNullOrWhiteSpace(c.AllocationBy) && LandedCostAllocation.Canonical(c.AllocationBy) == null)
                return $"Allocation By must be one of: {string.Join(", ", LandedCostAllocation.All)}.";
        }
        return null;
    }
}
