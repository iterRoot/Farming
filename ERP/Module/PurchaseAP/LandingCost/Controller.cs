using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using KamnttraApi.Modules.Administration.DocumentNumberRange;
using KamnttraApi.Modules.Financials.GLAccountDetermination;
using KamnttraApi.Modules.Financials.JournalEntry;
using KamnttraApi.Modules.Inventory.ItemsMaster;
using KamnttraApi.Modules.InventoryManagement.InventoryJournal;
using KamnttraApi.Modules.PurchaseAP.APInvoice;
using KamnttraApi.Modules.PurchaseAP.LandedCostType;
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

    public LandingCostController(MyDbContext db, ILandedCostJournalService journalService,
        IDocumentNumberRangeRepository docNums, IAPInvoiceJournalService invoiceJournal, AttachmentStorage storage)
    {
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
            .Where(b => b.LandedCost.Status == "O")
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
        lc.CostLines = await CostLinesFrom(dto);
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
        lc.BaseDocs  = dto.GoodsReceiptPOIds.Distinct().Select(gid => new LandedCostBaseDoc { GoodsReceiptPOId = gid }).ToList();
        lc.CostLines = await CostLinesFrom(dto);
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
        lc.UpdatedAt = DateTime.UtcNow;

        _db.RemoveRange(lc.BaseDocs);
        _db.RemoveRange(lc.CostLines);
        _db.RemoveRange(lc.Items);
        lc.BaseDocs  = dto.GoodsReceiptPOIds.Distinct().Select(gid => new LandedCostBaseDoc { GoodsReceiptPOId = gid }).ToList();
        lc.CostLines = await CostLinesFrom(dto);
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

        var closed = lc.BaseDocs.Where(b => b.GoodsReceiptPO.LandedCostClosed).Select(b => b.GoodsReceiptPO.DocNum).ToList();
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
        if (totalCost + totalCustoms <= 0) return BadRequest("Add at least one cost line, or customs, greater than zero.");
        var affects = lc.CustomsAffectsInventory;
        // What each row adds to item cost: its landed costs, plus its customs when customs affect inventory.
        decimal Capitalized(LandedCostItem r) => r.AllocatedCost + (affects ? r.CustomsValue : 0m);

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
                foreach (var g in rows.Where(r => r.CustomsValue != 0).GroupBy(r => r.CustomsGroup ?? ""))
                {
                    var account = dutyGroups.GetValueOrDefault(g.Key)?.CustomsExpenseAccount ?? gl.PurchaseExpense;
                    if (string.IsNullOrWhiteSpace(account))
                        throw new InvalidOperationException($"Customs don't affect inventory, but duty group '{g.Key}' has no customs expense account and Purchase Expense is not set in GL Account Determination (KGLD).");
                    expenses.Add((account!, g.Sum(r => r.CustomsValue)));
                }
                foreach (var r in rows) r.ExpensedValue += r.CustomsValue;
            }

            var credits = lc.CostLines.Select(c => (_journalService.AllocationAccountOf(c.CostType, gl), c.Amount)).ToList();
            credits.AddRange(CustomsCredits(rows, dutyGroups, gl));
            var broker = await _db.Set<BPEntity>().FirstAsync(x => x.Id == lc.VendorId);
            var je = _journalService.CreateJournalEntry(lc, broker, new LandedCostPosting(inventoryParts, expensed, credits, expenses));

            _db.RemoveRange(lc.Items);
            lc.Items = rows;
            lc.Status    = "O";
            lc.CustomsTotal = totalCustoms;
            lc.Total     = totalCost + totalCustoms;
            lc.UpdatedAt = DateTime.UtcNow;
            foreach (var b in lc.BaseDocs) { b.GoodsReceiptPO.LandedCostClosed = true; b.GoodsReceiptPO.UpdatedAt = DateTime.UtcNow; }

            await _db.SaveChangesAsync();
            lc.JournalEntryId = je.Id;

            var invoice = await BillBrokerAsync(lc, broker, billItem, totalCost, totalCustoms);
            lc.ApInvoiceId = invoice.Id;
            await _db.SaveChangesAsync();

            await tx.CommitAsync();

            var posted = await Load(lc.Id);
            return Ok(new
            {
                message         = $"Landed cost posted (journal entry {je.JrnlNo}) and billed to {broker.CardName} on {invoice.DocNum}.",
                journalEntryId  = je.Id,
                journalEntryNo  = je.JrnlNo,
                apInvoiceId     = invoice.Id,
                apInvoiceDocNum = invoice.DocNum,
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

    // The broker's bill: an Open A/P Invoice, one service line per cost line, each pointing back at the
    // landed cost (BaseType "LandedCost"). Its journal entry debits each cost type's allocation account
    // (the one the landed cost credited) against Accounts Payable, and it moves no stock.
    private async Task<APInvoice.APInvoice> BillBrokerAsync(LandedCost lc, BPEntity broker, ItemsMaster billItem, decimal totalCost, decimal totalCustoms)
    {
        var date = lc.PostingDate ?? lc.DocDate ?? DateTime.UtcNow;
        var refs = new[]
        {
            string.IsNullOrWhiteSpace(lc.FileNo) ? null : $"File No. {lc.FileNo}",
            string.IsNullOrWhiteSpace(lc.BillOfLadingNo) ? null : $"B/L {lc.BillOfLadingNo}",
            string.IsNullOrWhiteSpace(lc.Reference) ? null : $"Ref. {lc.Reference}",
            string.IsNullOrWhiteSpace(lc.Remarks) ? null : lc.Remarks,
        }.Where(x => x != null);
        var invoice = new APInvoice.APInvoice
        {
            DocNum      = _docNums.GenerateNextNumber("ApInvoice").DocNo,
            VendorId    = broker.Id,
            PostingDate = date,
            DueDate     = lc.DueDate ?? date,
            Status      = "O",
            Type        = "Service",
            Total       = totalCost + totalCustoms,
            Remarks     = Clip(string.Join(" · ", new[] { $"Landed Cost {lc.DocNum}" }.Concat(refs!)), 500),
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

        if (totalCustoms != 0)
        {
            var releases = lc.Items.Select(i => i.ReleaseNo).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            invoice.Items.Add(new APInvoiceLine
            {
                ItemId      = billItem.Id,
                ItemCode    = billItem.ItemCode,
                ItemName    = billItem.ItemName,
                Quantity    = 1,
                Price       = totalCustoms,
                Total       = totalCustoms,
                BaseEntry   = lc.Id,
                BaseType    = APInvoiceJournalService.LandedCostBaseType,
                DocCurrency = "USD",
                FreeText    = Clip($"Customs for Landed Cost {lc.DocNum}" + (releases.Count > 0 ? $" (release {string.Join(", ", releases)})" : ""), 254),
                CreatedAt   = DateTime.UtcNow,
            });
        }

        _db.Set<APInvoice.APInvoice>().Add(invoice);
        await _db.SaveChangesAsync();

        var je = _invoiceJournal.CreateJournalEntry(invoice, broker);
        je.BaseDocEntry = invoice.Id;
        await _db.SaveChangesAsync();
        return invoice;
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
        lc.ActualCustoms  = dto.ActualCustoms is decimal a ? Math.Round(a, 2) : null;
        lc.CustomsAffectsInventory = dto.CustomsAffectsInventory;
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
    private static IEnumerable<(string, decimal)> CustomsCredits(IEnumerable<LandedCostItem> rows, Dictionary<string, DutyGroupEntity> groups, GLAccountDetermination gl)
    {
        foreach (var g in rows.Where(r => r.CustomsValue != 0).GroupBy(r => r.CustomsGroup ?? ""))
        {
            var account = groups.GetValueOrDefault(g.Key)?.CustomsAllocationAccount ?? gl.InventoryOffset;
            if (string.IsNullOrWhiteSpace(account))
                throw new InvalidOperationException($"Duty group '{g.Key}' has no customs allocation account and Inventory Offset (GR/IR clearing) is not set in GL Account Determination (KGLD).");
            yield return (account!, g.Sum(r => r.CustomsValue));
        }
    }

    private static string? Trim(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length <= max ? t : t[..max];
    }

    // Cost lines from the request, each taking its type's Allocation By unless the line names its own.
    private async Task<List<LandedCostLine>> CostLinesFrom(LandedCostRequest dto)
    {
        var names = dto.CostLines.Select(c => c.CostType).Distinct().ToList();
        var types = await _db.Set<CostTypeEntity>().Where(t => names.Contains(t.Name)).ToDictionaryAsync(t => t.Name);
        return dto.CostLines.Select(c => new LandedCostLine
        {
            CostType     = c.CostType,
            AllocationBy = LandedCostAllocation.Canonical(c.AllocationBy)
                           ?? (types.TryGetValue(c.CostType, out var t) ? t.AllocationBy : LandedCostAllocation.CashValue),
            Amount       = c.Amount,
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
        CreatedAt = lc.CreatedAt, UpdatedAt = lc.UpdatedAt,
        BaseDocs = lc.BaseDocs.Select(b => new LandedCostBaseDocResponse
        {
            Id = b.Id, GoodsReceiptPOId = b.GoodsReceiptPOId, DocNum = b.GoodsReceiptPO?.DocNum,
            Total = b.GoodsReceiptPO?.Total, VendorName = b.GoodsReceiptPO?.Vendor?.CardName,
        }).ToList(),
        CostLines = lc.CostLines.OrderBy(c => c.Id).Select(c => new LandedCostLineResponse
        {
            Id = c.Id, CostType = c.CostType, AllocationBy = c.AllocationBy, Amount = c.Amount, Remarks = c.Remarks,
            IncludeForCustoms = c.IncludeForCustoms,
        }).ToList(),
    };

    private static LandedCostAttachmentResponse AttachmentOf(LandedCostAttachment a) => new()
    {
        Id = a.Id, FileName = a.FileName, FileSize = a.FileSize, ContentType = a.ContentType, UploadedDate = a.UploadedDate,
    };

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];

    private async Task<LandedCost?> Load(int id) =>
        await _db.Set<LandedCost>()
            .Include(x => x.Vendor)
            .Include(x => x.BaseDocs).ThenInclude(b => b.GoodsReceiptPO).ThenInclude(g => g.Vendor)
            .Include(x => x.CostLines)
            .Include(x => x.Items)
            .Include(x => x.Attachments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);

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
        var closed = receipts.Where(r => r.LandedCostClosed).Select(r => r.DocNum).ToList();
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
