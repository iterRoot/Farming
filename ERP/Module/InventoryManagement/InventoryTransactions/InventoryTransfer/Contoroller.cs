using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using KamnttraApi.Core;
using KamnttraApi.Modules.Inventory.StockTransferRequest;
using KamnttraApi.Modules.InventoryManagement.InventoryJournal;
using StockLedger     = KamnttraApi.Modules.InventoryManagement.InventoryJournal.InventoryJournal;
using WarehouseEntity = KamnttraApi.Modules.Sale.Warehouse.Warehouse;

namespace KamnttraApi.Modules.Inventory.StockTransfer;

public class StockTransferController : MyController
{
    private readonly IMapper                          _mapper;
    private readonly IStockTransferRepository         _repository;
    private readonly IStockTransferRequestRepository? _strRepository;
    private readonly MyDbContext                      _db;
    private readonly IInventoryPostingService         _inventoryPosting;

    public StockTransferController(
        IStockTransferRepository          repository,
        IMapper                           mapper,
        MyDbContext                       db,
        IInventoryPostingService          inventoryPosting,
        IStockTransferRequestRepository?  strRepository = null)
    {
        _mapper        = mapper;
        _repository    = repository;
        _strRepository = strRepository;
        _db            = db;
        _inventoryPosting = inventoryPosting;
    }

    // ═══════════════════════════════════════════════════════════════
    // GET ALL
    // ═══════════════════════════════════════════════════════════════
    
    [HttpGet]
    public IActionResult Gets(
        [FromQuery] string?   fromWarehouse = null,
        [FromQuery] string?   toWarehouse   = null,
        [FromQuery] string?   cardCode      = null,
        [FromQuery] DateTime? from          = null,
        [FromQuery] DateTime? to            = null)
    {
        var query = _repository.GetAll().Include(s => s.Lines).AsQueryable();

        if (!string.IsNullOrEmpty(fromWarehouse)) query = query.Where(s => s.FromWarehouse == fromWarehouse);
        if (!string.IsNullOrEmpty(toWarehouse))   query = query.Where(s => s.ToWarehouse   == toWarehouse);
        if (!string.IsNullOrEmpty(cardCode))      query = query.Where(s => s.CardCode      == cardCode);
        if (from.HasValue) query = query.Where(s => s.PostingDate >= from.Value);
        if (to.HasValue)   query = query.Where(s => s.PostingDate <= to.Value);

        var result = query.OrderByDescending(s => s.PostingDate)
                          .ThenByDescending(s => s.Id)
                          .ToList();
        return Ok(_mapper.Map<List<StockTransferResponse>>(result));
    }

    // ═══════════════════════════════════════════════════════════════
    // GET BY ID
    // ═══════════════════════════════════════════════════════════════
    
    [HttpGet("{id:int}")]
    public IActionResult Get(int id)
    {
        var doc = _repository.GetAll()
            .Include(s => s.Lines)
            .FirstOrDefault(s => s.Id == id);

        if (doc == null) return NotFound($"Stock Transfer {id} not found");
        return Ok(_mapper.Map<StockTransferResponse>(doc));
    }

    // ═══════════════════════════════════════════════════════════════
    // CREATE — moves the stock out of the From warehouse and into the To
    // warehouse. Both sides carry the same cost, so there is no journal entry.
    // ═══════════════════════════════════════════════════════════════
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] StockTransferCreateRequest request)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        if (request.Lines == null || !request.Lines.Any())
            return BadRequest("At least one item line is required");

        if (request.FromWarehouse == request.ToWarehouse)
            return BadRequest("From Warehouse and To Warehouse must be different");

        var missingItems = request.Lines.Where(l => string.IsNullOrWhiteSpace(l.ItemNo)).ToList();
        if (missingItems.Any())
            return BadRequest("All lines must have an Item No.");

        var entity = _mapper.Map<StockTransfer>(request);
        entity.DocNo         = GenerateDocNo();
        entity.Number        = GenerateNumber();
        entity.TotalQuantity = request.Lines.Sum(l => l.Quantity);
        entity.VersionNum    = 1;
        entity.CreatedAt     = DateTime.UtcNow;
        entity.InActive      = false;

        if (string.IsNullOrEmpty(entity.JournalRemarks))
            entity.JournalRemarks = $"Stock Transfers - {entity.DocNo}";

        int lineNum = 1;
        foreach (var lr in request.Lines)
        {
            var line = _mapper.Map<StockTransferLine>(lr);
            line.LineNum         = lineNum++;
            line.ItemNo          = lr.ItemNo.Trim();
            line.ItemDescription = lr.ItemDescription ?? lr.ItemNo;
            line.FromWarehouse   = string.IsNullOrEmpty(lr.FromWarehouse) ? request.FromWarehouse : lr.FromWarehouse;
            line.ToWarehouse     = string.IsNullOrEmpty(lr.ToWarehouse)   ? request.ToWarehouse   : lr.ToWarehouse;
            line.ToBinLocation   = string.IsNullOrEmpty(lr.ToBinLocation) ? request.ToBinLocation : lr.ToBinLocation;
            line.LineTotal       = line.Quantity * line.UnitPrice;
            line.CreatedAt       = DateTime.UtcNow;
            line.InActive        = false;
            entity.Lines.Add(line);
        }

        var error = await CheckLinesAsync(entity.Lines);
        if (error != null) return BadRequest(error);

        // The document and its stock movements are saved together: if one fails, neither is kept.
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            _repository.Add(entity);
            _repository.Commit();

            foreach (var line in entity.Lines)
                await _inventoryPosting.PostTransferAsync(line.ItemNo, line.FromWarehouse!, line.ToWarehouse!, line.Quantity,
                    "Stock Transfer", "StockTransfer", entity.Id, entity.DocNo, entity.PostingDate, line.Batches);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync();
            return BadRequest(ex.Message);
        }

        return Ok(new
        {
            message = "Stock Transfer created successfully",
            id      = entity.Id,
            docNo   = entity.DocNo,
            number  = entity.Number,
        });
    }

    // ═══════════════════════════════════════════════════════════════
    // UPDATE
    // ═══════════════════════════════════════════════════════════════
    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] StockTransferUpdateRequest request)
    {
        var doc = _repository.GetAll()
            .Include(s => s.Lines)
            .FirstOrDefault(s => s.Id == id);

        if (doc == null) return NotFound($"Stock Transfer {id} not found");

        // Once the stock has moved, what moved is history: only the descriptive fields can still change.
        // (Transfers saved before transfers moved stock have no movements and stay fully editable.)
        if (_db.Set<StockLedger>().Any(l => l.BaseDocType == "StockTransfer" && l.BaseDocEntry == id))
        {
            if (MovesDifferently(doc, request))
                return BadRequest($"{doc.DocNo} has already moved its stock, so its items, quantities, warehouses and posting date can't change. " +
                                  "Make another transfer to move the stock back, then a new one with the right details.");
            doc.DocumentDate   = request.DocumentDate;
            doc.CardCode       = request.CardCode;
            doc.CardName       = request.CardName;
            doc.ContactPerson  = request.ContactPerson;
            doc.ShipTo         = request.ShipTo;
            doc.ReferencedDoc  = request.ReferencedDoc;
            doc.SalesEmployee  = request.SalesEmployee;
            doc.JournalRemarks = request.JournalRemarks;
            doc.Remarks        = request.Remarks;
            doc.UpdatedAt      = DateTime.UtcNow;
            doc.VersionNum    += 1;
            _repository.Commit();
            return NoContent();
        }

        if (request.FromWarehouse == request.ToWarehouse)
            return BadRequest("From Warehouse and To Warehouse must be different");

        _mapper.Map(request, doc);
        doc.TotalQuantity  = request.Lines.Sum(l => l.Quantity);
        doc.UpdatedAt      = DateTime.UtcNow;
        doc.VersionNum    += 1;

        doc.Lines.Clear();
        int lineNum = 1;
        foreach (var lr in request.Lines)
        {
            var line = _mapper.Map<StockTransferLine>(lr);
            line.LineNum         = lineNum++;
            line.ItemNo          = lr.ItemNo.Trim();
            line.ItemDescription = lr.ItemDescription ?? lr.ItemNo;
            line.FromWarehouse   = string.IsNullOrEmpty(lr.FromWarehouse) ? request.FromWarehouse : lr.FromWarehouse;
            line.ToWarehouse     = string.IsNullOrEmpty(lr.ToWarehouse)   ? request.ToWarehouse   : lr.ToWarehouse;
            line.ToBinLocation   = string.IsNullOrEmpty(lr.ToBinLocation) ? request.ToBinLocation : lr.ToBinLocation;
            line.LineTotal       = line.Quantity * line.UnitPrice;
            line.CreatedAt       = DateTime.UtcNow;
            line.InActive        = false;
            doc.Lines.Add(line);
        }

        _repository.Update(doc);
        _repository.Commit();
        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════
    // DELETE
    // ═══════════════════════════════════════════════════════════════
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
    {
        var doc = _repository.GetSingle(s => s.Id == id);
        if (doc == null) return NotFound($"Stock Transfer {id} not found");

        doc.DeletedAt = DateTime.UtcNow;
        _repository.Remove(doc);
        _repository.Commit();
        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════
    // COPY FROM — pull lines from a Stock Transfer Request
    // Returns a pre-filled StockTransfer payload (not saved yet)
    // so the frontend can show the form pre-populated
    // ═══════════════════════════════════════════════════════════════
    
    [HttpPost("CopyFrom")]
    public IActionResult CopyFrom([FromBody] CopyFromRequest request)
    {
        if (_strRepository == null)
            return BadRequest("Stock Transfer Request repository not available");

        if (request.SourceDocType != "KSTR")
            return BadRequest($"Unsupported source document type '{request.SourceDocType}'");

        var source = _strRepository.GetAll()
            .Include(s => s.Lines)
            .FirstOrDefault(s => s.Id == request.SourceDocEntry);

        if (source == null)
            return NotFound($"Stock Transfer Request {request.SourceDocEntry} not found");

        if (source.Status == "X")
            return BadRequest("Cannot copy from a Cancelled Stock Transfer Request");

        var today = DateTime.UtcNow.Date;

        // Return a pre-filled request for the frontend to show
        var result = new
        {
            // Header
            series          = source.Series,
            postingDate     = today,
            documentDate    = today,
            cardCode        = source.CardCode,
            cardName        = source.CardName,
            contactPerson   = source.ContactPerson,
            shipTo          = source.ShipTo,
            fromWarehouse   = source.FromWarehouse,
            toWarehouse     = source.ToWarehouse,
            priceList       = source.PriceList,
            referencedDoc   = source.DocNo,
            baseDocEntry    = source.Id,
            baseDocType     = "KSTR",
            salesEmployee   = source.SalesEmployee,
            journalRemarks  = $"Stock Transfers - (From {source.DocNo})",
            remarks         = source.Remarks,
            // Lines
            lines = source.Lines.Select((l, i) => new
            {
                lineNum         = i + 1,
                itemNo          = l.ItemNo,
                itemDescription = l.ItemDescription,
                fromWarehouse   = l.FromWarehouse,
                fromBinLocation = (string?)null,
                toWarehouse     = l.ToWarehouse,
                toBinLocation   = (string?)null,
                quantity        = l.Quantity,
                uoMCode        = l.UoMCode,
                uoMName        = l.UoMName,
                unitPrice      = l.UnitPrice,
                firstPrice     = l.UnitPrice,
                remarks        = l.Remarks,
            }).ToList(),
            // Meta
            sourceDocNo  = source.DocNo,
            sourceStatus = source.Status,
        };

        return Ok(result);
    }

    // ═══════════════════════════════════════════════════════════════
    // HELPERS
    // ═══════════════════════════════════════════════════════════════

    // Everything that can be refused up front, with the warehouse and item codes put in their stored spelling.
    private async Task<string?> CheckLinesAsync(IEnumerable<StockTransferLine> lines)
    {
        var stocked    = await _inventoryPosting.StockedItemsAsync(lines.Select(l => l.ItemNo));
        var warehouses = await _db.Set<WarehouseEntity>().Select(w => w.Code).ToListAsync();
        foreach (var line in lines)
        {
            if (line.Quantity <= 0) return $"Line {line.LineNum}: the quantity must be above zero.";
            if (!stocked.Contains(line.ItemNo)) return $"Line {line.LineNum}: {line.ItemNo} isn't an item kept in stock, so it can't be transferred.";
            foreach (var code in new[] { line.FromWarehouse, line.ToWarehouse })
                if (!warehouses.Any(w => SameCode(w, code))) return $"Line {line.LineNum}: warehouse '{code}' does not exist.";
            line.FromWarehouse = warehouses.First(w => SameCode(w, line.FromWarehouse));
            line.ToWarehouse   = warehouses.First(w => SameCode(w, line.ToWarehouse));
            if (line.FromWarehouse == line.ToWarehouse) return $"Line {line.LineNum}: From Warehouse and To Warehouse must be different.";
        }
        return null;
    }

    private static bool SameCode(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool MovesDifferently(StockTransfer doc, StockTransferUpdateRequest request)
    {
        var old = doc.Lines.OrderBy(l => l.LineNum).ToList();
        // A plain date from the screen has no time zone and is stored as midnight UTC, so it is compared as it is.
        static DateTime Day(DateTime d) => d.Kind == DateTimeKind.Local ? d.ToUniversalTime().Date : d.Date;
        if (Day(doc.PostingDate) != Day(request.PostingDate) || old.Count != request.Lines.Count) return true;
        return old.Zip(request.Lines).Any(p =>
            !SameCode(p.First.ItemNo, p.Second.ItemNo) || p.First.Quantity != p.Second.Quantity
            || !SameCode(p.First.FromWarehouse, string.IsNullOrEmpty(p.Second.FromWarehouse) ? request.FromWarehouse : p.Second.FromWarehouse)
            || !SameCode(p.First.ToWarehouse, string.IsNullOrEmpty(p.Second.ToWarehouse) ? request.ToWarehouse : p.Second.ToWarehouse));
    }

    private string GenerateDocNo()
    {
        var year   = DateTime.Now.Year;
        var prefix = $"STO-{year}-";
        var last   = _repository.GetAll()
            .Where(s => s.DocNo.StartsWith(prefix))
            .OrderByDescending(s => s.Id)
            .FirstOrDefault();

        if (last == null) return $"{prefix}00001";
        var parts = last.DocNo.Split('-');
        return parts.Length >= 3 && int.TryParse(parts[2], out int n)
            ? $"{prefix}{(n + 1):D5}"
            : $"{prefix}00001";
    }

    private int GenerateNumber()
    {
        var last = _repository.GetAll()
            .OrderByDescending(s => s.Number)
            .FirstOrDefault();
        return (last?.Number ?? 0) + 1;
    }
}