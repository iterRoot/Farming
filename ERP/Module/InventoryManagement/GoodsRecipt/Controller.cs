using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using KamnttraApi.Core;
using KamnttraApi.Services;
using KamnttraApi.Modules.InventoryManagement.InventoryJournal;
// ✅ Alias to avoid conflict between namespace and class both named ItemsMaster
using ItemsMasterEntity = KamnttraApi.Modules.Inventory.ItemsMaster.ItemsMaster;
using BPEntity = KamnttraApi.Modules.BusinessPartners.BusinessPartnersMaster.BusinessPartnersMaster;

namespace KamnttraApi.Modules.Inventory.GoodsReceipt;

public class GoodsReceiptController : MyController
{
    private readonly IGoodsReceiptRepository _repository;
    private readonly IMapper                 _mapper;
    private readonly IDocumentNumberService  _docNumber;
    private readonly MyDbContext             _db;
    private readonly IInventoryPostingService _inventoryPosting;

    public GoodsReceiptController(
        IGoodsReceiptRepository repository,
        IMapper                 mapper,
        IDocumentNumberService  docNumber,
        MyDbContext             db,
        IInventoryPostingService inventoryPosting)
    {
        _repository = repository;
        _mapper     = mapper;
        _docNumber  = docNumber;
        _db         = db;
        _inventoryPosting = inventoryPosting;
    }

    // ── GET /GoodsReceipt ──────────────────────────────────────
    [HttpGet]
    public IActionResult Gets()
    {
        var query   = _repository.GetAll().Include(x => x.Lines);
        var results = _mapper.ProjectTo<GoodsReceiptListResponse>(query).ToList();
        return Ok(results);
    }

    // ── GET /GoodsReceipt/{id} ─────────────────────────────────
    [HttpGet("{id:int}")]
    public IActionResult Get(int id)
    {
        var entity = _repository.GetAll()
            .Include(x => x.Lines)
            .FirstOrDefault(x => x.Id == id);
        if (entity == null) return NotFound();
        return Ok(_mapper.Map<GoodsReceiptListResponse>(entity));
    }

    // ── POST /GoodsReceipt ─────────────────────────────────────
    // ✅ Fix 1: [AllowAnonymous] — was missing (caused 405)
    // ✅ Fix 2: Auto DocNo from DocumentNumberRange
    // ✅ Fix 3: Vendor lookup → CustomerCode / CustomerName
    // ✅ Fix 4: Item lookup → ItemCode / ItemName per line
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] GoodsReceiptInsertListRequest request)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (request.Lines == null || request.Lines.Count == 0)
            return BadRequest("Add at least one line before saving.");
        if (request.Lines.Any(l => l.ItemId <= 0 || l.Quantity <= 0))
            return BadRequest("Every line needs an item and a quantity above zero.");

        // ✅ Vendor lookup → fill CustomerCode / CustomerName
        if (request.VendorId.HasValue && request.VendorId > 0)
        {
            var vendor = await _db.Set<BPEntity>()
                .FirstOrDefaultAsync(x => x.Id == request.VendorId.Value);
            if (vendor != null)
            {
                request.CustomerCode = vendor.Code;
                request.CustomerName = vendor.CardName;
            }
        }

        var entity = _mapper.Map<GoodsReceipt>(request);
        entity.CreatedAt = DateTime.UtcNow;
        entity.InActive  = false;

        // ✅ Auto-fill ItemCode / ItemName per line
        int ln = 1;
        foreach (var line in entity.Lines)
        {
            var reqLine = request.Lines.ElementAtOrDefault(ln - 1);
            if (reqLine?.ItemId > 0)
            {
                var item = await _db.Set<ItemsMasterEntity>()
                    .FirstOrDefaultAsync(x => x.Id == reqLine.ItemId);
                if (item != null)
                {
                    line.ItemCode = item.ItemCode ?? line.ItemCode;
                    line.ItemName = item.ItemName ?? line.ItemName;
                }
            }
            line.LineNum = ln++;
        }

        // Check batch / serial numbers for every line before anything is saved.
        var whs = await _inventoryPosting.ResolveWarehouseCodeAsync(null);
        var postDate = entity.PostingDate == default ? DateTime.UtcNow : entity.PostingDate;
        var tally = new KamnttraApi.Modules.InventoryManagement.InventoryJournal.BatchTally();
        foreach (var line in entity.Lines)
        {
            var batchError = await _inventoryPosting.CheckBatchesAsync(tally, line.ItemCode, whs, line.Qty, line.Batches,
                KamnttraApi.Modules.InventoryManagement.InventoryJournal.BatchFlow.In, postDate);
            if (batchError != null) return BadRequest(batchError);
        }

        // Number the document only once it is known to be acceptable, so refusals don't burn numbers.
        string docNo;
        try { docNo = _docNumber.Next("GoodsReceipt"); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
        entity.DocNo = docNo;

        // Document and stock ledger are saved together: if posting fails, neither is kept.
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            _repository.Add(entity);
            _repository.Commit();

            // Track each received line in the Inventory Journal (default warehouse), at the line's
            // net unit cost: its Total ÷ Qty when it has a total, else its price (the header discount
            // isn't reliably filled in on this document, so only the line counts).
            // The journal takes the value the ledger recorded: a standard-cost item enters at its
            // standard, whatever price was typed.
            var moved = new List<(string? ItemCode, decimal Cost)>();
            foreach (var line in entity.Lines)
            {
                var unitCost = line.Qty > 0
                    ? KamnttraApi.Modules.PurchaseAP.PurchaseLineCost.LineValue(line.Qty, line.Price, line.Total) / line.Qty
                    : line.Price;
                var cost = await _inventoryPosting.PostInAsync(
                    line.ItemCode, whs, line.Qty, unitCost,
                    "Goods Receipt", "GoodsReceipt", entity.Id, docNo, postDate,
                    entity.CustomerCode, entity.CustomerName, batches: line.Batches);
                moved.Add((line.ItemCode, cost));
            }
            new StockCostJournal(_db).Create(StockCostJournal.Movement.Receipt, "KGRC", entity.Id, docNo, postDate,
                $"Goods Receipt {docNo}", moved);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync();
            return BadRequest(ex.Message);
        }

        return Ok(new { message = "Goods Receipt saved successfully", id = entity.Id, docNo });
    }

    // ── PUT /GoodsReceipt/{id} ─────────────────────────────────
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] GoodsReceiptInsertListRequest request)
    {
        var entity = _repository.GetAll()
            .Include(x => x.Lines)
            .FirstOrDefault(x => x.Id == id);
        if (entity == null) return NotFound();
        if (entity.Status == "Closed")
            return BadRequest("Cannot edit a Closed Goods Receipt");

        var existingDocNo = entity.DocNo;
        _db.RemoveRange(entity.Lines);

        // Vendor lookup → CustomerCode / CustomerName
        if (request.VendorId.HasValue && request.VendorId > 0)
        {
            var vendor = await _db.Set<BPEntity>()
                .FirstOrDefaultAsync(x => x.Id == request.VendorId.Value);
            if (vendor != null)
            {
                request.CustomerCode = vendor.Code;
                request.CustomerName = vendor.CardName;
            }
        }

        _mapper.Map(request, entity);
        entity.DocNo     = existingDocNo;   // ✅ preserve original
        entity.UpdatedAt = DateTime.UtcNow;

        int ln = 1;
        foreach (var line in entity.Lines)
        {
            var reqLine = request.Lines.ElementAtOrDefault(ln - 1);
            if (reqLine?.ItemId > 0)
            {
                var item = await _db.Set<ItemsMasterEntity>()
                    .FirstOrDefaultAsync(x => x.Id == reqLine.ItemId);
                if (item != null)
                {
                    line.ItemCode = item.ItemCode ?? line.ItemCode;
                    line.ItemName = item.ItemName ?? line.ItemName;
                }
            }
            line.LineNum = ln++;
        }

        _repository.Update(entity);
        _repository.Commit();
        return NoContent();
    }

    // ── DELETE /GoodsReceipt/{id} ──────────────────────────────
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
    {
        var entity = _repository.GetSingle(x => x.Id == id);
        if (entity == null) return NotFound();
        _repository.Remove(entity);
        _repository.Commit();
        return NoContent();
    }
}