using Microsoft.EntityFrameworkCore;
using KamnttraApi.Modules.Inventory.ItemsMaster;
using WarehouseEntity  = KamnttraApi.Modules.Sale.Warehouse.Warehouse;
using InventoryBalance = KamnttraApi.Modules.Sale.Inventory.Inventory;

namespace KamnttraApi.Modules.InventoryManagement.InventoryJournal;

// ═══════════════════════════════════════════════════════════════
// Shared stock-posting logic called from every document that moves
// inventory (Goods Receipt PO, Delivery, ...). For each movement it:
//   1. writes one InventoryJournal row (the audit trail),
//   2. updates the running Inventory balance row for that item+warehouse,
//   3. values the movement by the item's valuation method:
//        MovingAverage — inbound blends into the item's average; outbound at the average.
//        Standard      — the item's cost is a fixed standard: receipts enter at standard and the
//                        difference is recorded as a price variance; issues leave at standard.
//        FIFO          — each receipt is a cost layer (KCLY); issues consume the oldest layers
//                        first and are valued at what those layers cost.
// Callers add these calls inside their own existing DB transaction and
// SaveChangesAsync — this service only tracks entities, it never saves.
// ═══════════════════════════════════════════════════════════════
public interface IInventoryPostingService
{
    // Throws if no warehouse is configured — see the implementation for why.
    Task<string> GetDefaultWarehouseCodeAsync();

    /// <summary>
    /// Returns <paramref name="requested"/> when it names a real warehouse,
    /// or the default warehouse when it is null/blank. Throws on an unknown code.
    /// </summary>
    Task<string> ResolveWarehouseCodeAsync(string? requested);

    /// <summary>Posts stock in and returns the value it was recorded at (quantity × standard for standard-cost items).</summary>
    Task<decimal> PostInAsync(string itemCode, string whsCode, decimal qty, decimal unitCost,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        string? cardCode = null, string? cardName = null, IReadOnlyList<BatchLine>? batches = null);

    /// <summary>
    /// Brings returned goods back into stock at the item's current moving-average
    /// cost, so a return does not move the average. Never post a return at the
    /// selling price — that would inflate the item's cost. Returns the value the
    /// goods came back at, for the journal entry.
    /// </summary>
    Task<decimal> PostReturnInAsync(string itemCode, string whsCode, decimal qty,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        string? cardCode = null, string? cardName = null, IReadOnlyList<BatchLine>? batches = null);

    /// <summary>
    /// Moves stock between two warehouses at the cost it already carries: the item's average (or
    /// standard) doesn't change, and FIFO layers keep their date and cost. The inventory value as a
    /// whole is unchanged, so there is nothing to post to the G/L. Throws when the source warehouse
    /// holds less than <paramref name="qty"/>.
    /// </summary>
    Task PostTransferAsync(string itemCode, string fromWhs, string toWhs, decimal qty,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        IReadOnlyList<BatchLine>? batches = null);

    /// <summary>
    /// The items among <paramref name="itemCodes"/> that are carried in stock. Services and items with
    /// "Stock Item" switched off are left out: documents must not move stock for them.
    /// </summary>
    Task<HashSet<string>> StockedItemsAsync(IEnumerable<string?> itemCodes);

    /// <summary>Posts stock out and returns the total cost the movement was valued at.</summary>
    Task<decimal> PostOutAsync(string itemCode, string whsCode, decimal qty,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        string? cardCode = null, string? cardName = null, IReadOnlyList<BatchLine>? batches = null, bool allowExpired = false);

    /// <summary>
    /// Checks a line's batch/serial numbers without posting anything — call it for every line of a
    /// document (sharing one tally) before saving, so a bad number is refused before the document exists.
    /// Returns an error message, or null when the line is fine.
    /// </summary>
    Task<string?> CheckBatchesAsync(BatchTally tally, string itemCode, string whsCode, decimal qty,
        IReadOnlyList<BatchLine>? batches, BatchFlow flow, DateTime postingDate);

    /// <summary>
    /// What an issue of this quantity would be valued at right now, without posting it —
    /// used by documents that build their cost-of-goods entry before the stock moves.
    /// </summary>
    decimal PreviewIssueCost(string itemCode, string whsCode, decimal qty);

    /// <summary>Re-prices every open cost layer of a FIFO item (used by Stock Revaluation).</summary>
    void RevalueLayers(string itemCode, decimal newCost);

    /// <summary>Open layers, oldest first, including ones added earlier in this unit of work.</summary>
    List<InventoryCostLayer> OpenLayers(string itemCode, string? whsCode = null);
}

public static class Valuation
{
    public const string MovingAverage = "MovingAverage";
    public const string Standard      = "Standard";
    public const string Fifo          = "FIFO";
    public static readonly string[] All = { MovingAverage, Standard, Fifo };

    public static string Of(string? method) =>
        (method ?? "").Replace(" ", "").ToUpperInvariant() switch
        {
            "FIFO"     => Fifo,
            "STANDARD" => Standard,
            _          => MovingAverage,
        };

    /// <summary>The canonical name for a method typed by a user, or null when it isn't one of ours.</summary>
    public static string? Canonical(string? method)
    {
        var key = (method ?? "").Replace(" ", "").ToUpperInvariant();
        return key switch
        {
            "MOVINGAVERAGE" => MovingAverage,
            "STANDARD" or "STANDARDCOST" => Standard,
            "FIFO" => Fifo,
            _ => null,
        };
    }
}

public class InventoryPostingService : IInventoryPostingService
{
    private readonly MyDbContext _db;
    private readonly BatchTracker _batches;
    public InventoryPostingService(MyDbContext db) { _db = db; _batches = new BatchTracker(db); }

    public async Task<string?> CheckBatchesAsync(BatchTally tally, string itemCode, string whsCode, decimal qty,
        IReadOnlyList<BatchLine>? batches, BatchFlow flow, DateTime postingDate)
    {
        var item = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(i => i.ItemCode == itemCode);
        if (item == null) return $"Item {itemCode} not found.";
        return await _batches.ValidateAsync(tally, item, whsCode, qty, batches, flow, postingDate);
    }

    // A stock movement must land in a warehouse. If none is configured we throw
    // rather than return null — silently skipping the posting would let the
    // document and its journal entry save while the stock ledger recorded
    // nothing, leaving the G/L and the ledger permanently out of sync.
    public async Task<string> GetDefaultWarehouseCodeAsync()
    {
        var whs = await _db.Set<WarehouseEntity>().FirstOrDefaultAsync(w => w.IsDefault)
                  ?? await _db.Set<WarehouseEntity>().OrderBy(w => w.Id).FirstOrDefaultAsync();

        if (whs == null)
            throw new InvalidOperationException(
                "No warehouse is configured. Create a warehouse (Inventory → Warehouse) "
                + "before posting documents that move stock.");

        return whs.Code;
    }

    public async Task<string> ResolveWarehouseCodeAsync(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
            return await GetDefaultWarehouseCodeAsync();

        var code = requested.Trim();
        var exists = await _db.Set<WarehouseEntity>()
            .AnyAsync(w => w.Code.ToUpper() == code.ToUpper());

        if (!exists)
            throw new InvalidOperationException($"Warehouse \"{requested}\" does not exist.");

        return code;
    }

    public async Task<HashSet<string>> StockedItemsAsync(IEnumerable<string?> itemCodes)
    {
        var codes = itemCodes.Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
        var items = await _db.Set<ItemsMaster>().Where(i => codes.Contains(i.ItemCode)).ToListAsync();
        return items.Where(PurchaseAP.PurchaseLineAccounts.IsStocked).Select(i => i.ItemCode).ToHashSet();
    }

    public Task<decimal> PostInAsync(string itemCode, string whsCode, decimal qty, decimal unitCost,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        string? cardCode = null, string? cardName = null, IReadOnlyList<BatchLine>? batches = null)
        => PostInCore(itemCode, whsCode, qty, unitCost, transType, baseDocType, baseDocEntry, baseDocNum, postingDate,
            cardCode, cardName, batches, BatchFlow.In);

    private async Task<decimal> PostInCore(string itemCode, string whsCode, decimal qty, decimal unitCost,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        string? cardCode, string? cardName, IReadOnlyList<BatchLine>? batches, BatchFlow flow)
    {
        if (qty <= 0) return 0m;

        var item = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(i => i.ItemCode == itemCode)
                   ?? throw new InvalidOperationException($"Item {itemCode} not found.");

        var batchError = await _batches.ValidateAsync(null, item, whsCode, qty, batches, flow, postingDate);
        if (batchError != null) throw new InvalidOperationException(batchError);

        var balance = await GetOrCreateBalanceAsync(itemCode, whsCode);
        var method  = Valuation.Of(item.ValuationMethod);

        var currentQty = balance.Balance;
        var newQty     = currentQty + qty;
        decimal ledgerUnit, valueBalance, variance = 0m;

        if (method == Valuation.Fifo)
        {
            _db.Set<InventoryCostLayer>().Add(new InventoryCostLayer
            {
                ItemCode = itemCode, WhsCode = whsCode, ReceivedDate = DateTime.SpecifyKind(postingDate.Date, DateTimeKind.Utc),
                SourceDocType = baseDocType, SourceDocEntry = baseDocEntry, SourceDocNum = baseDocNum,
                InitialQty = qty, RemainingQty = qty, UnitCost = unitCost, CreatedAt = DateTime.UtcNow,
            });
            item.ItemCost = NextIssueCost(itemCode, item.ItemCost);
            ledgerUnit    = unitCost;
            valueBalance  = OpenLayers(itemCode, whsCode).Sum(l => l.RemainingQty * l.UnitCost);
        }
        else if (method == Valuation.Standard)
        {
            var std = item.ItemCost;
            if (std <= 0)
                throw new InvalidOperationException(
                    $"Item {itemCode} uses standard costing but has no standard cost. Set its Item Cost first, then receive it.");
            variance     = Math.Round((unitCost - std) * qty, 4);
            ledgerUnit   = std;                       // stock is carried at standard
            valueBalance = newQty * std;
        }
        else
        {
            // Moving-average cost: blend the incoming lot's cost into the item's average. The item has
            // one cost for all warehouses, so it blends with everything on hand, not just with what
            // this warehouse holds (otherwise a receipt into an empty warehouse re-prices all stock).
            var currentCost = item.ItemCost;
            var onHand      = await OnHandAsync(itemCode);
            var newAvgCost  = onHand + qty == 0 ? unitCost : ((onHand * currentCost) + (qty * unitCost)) / (onHand + qty);
            if (newAvgCost < 0) newAvgCost = unitCost;   // oversold stock can push the blend below zero
            item.ItemCost   = newAvgCost;
            ledgerUnit      = unitCost;
            valueBalance    = newQty * newAvgCost;
        }
        item.UpdatedAt = DateTime.UtcNow;

        balance.InQty    += qty;
        balance.Balance   = newQty;
        balance.UpdatedAt = DateTime.UtcNow;

        _db.Set<InventoryJournal>().Add(new InventoryJournal
        {
            ItemCode     = itemCode,
            WhsCode      = whsCode,
            PostingDate  = postingDate,
            TransType    = transType,
            BaseDocType  = baseDocType,
            BaseDocEntry = baseDocEntry,
            BaseDocNum   = baseDocNum,
            CardCode     = cardCode,
            CardName     = cardName,
            InQty        = qty,
            OutQty       = 0,
            UnitCost     = ledgerUnit,
            TransValue   = qty * ledgerUnit,
            QtyBalance   = newQty,
            ValueBalance = valueBalance,
            PriceVariance = variance,
            CreatedAt    = DateTime.UtcNow,
            InActive     = false,
        });

        await _batches.ApplyAsync(item, whsCode, batches, flow, postingDate, transType, baseDocType, baseDocEntry, baseDocNum, cardCode);
        return qty * ledgerUnit;
    }

    public async Task<decimal> PostReturnInAsync(string itemCode, string whsCode, decimal qty,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        string? cardCode = null, string? cardName = null, IReadOnlyList<BatchLine>? batches = null)
    {
        if (qty <= 0) return 0m;

        var item = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(i => i.ItemCode == itemCode)
                   ?? throw new InvalidOperationException($"Item {itemCode} not found.");

        // Returning at the current average leaves the average unchanged.
        return await PostInCore(itemCode, whsCode, qty, item.ItemCost,
            transType, baseDocType, baseDocEntry, baseDocNum, postingDate, cardCode, cardName, batches, BatchFlow.ReturnIn);
    }

    public async Task PostTransferAsync(string itemCode, string fromWhs, string toWhs, decimal qty,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        IReadOnlyList<BatchLine>? batches = null)
    {
        if (qty <= 0) return;

        var item = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(i => i.ItemCode == itemCode)
                   ?? throw new InvalidOperationException($"Item {itemCode} not found.");
        var from = await GetOrCreateBalanceAsync(itemCode, fromWhs);
        if (from.Balance < qty)
            throw new InvalidOperationException(
                $"Warehouse {fromWhs} has {from.Balance:0.####} of {itemCode}, so {qty:0.####} can't be moved out of it.");

        // Expired batches may be moved (to a quarantine warehouse, for example); they still can't be sold.
        var batchError = await _batches.ValidateAsync(null, item, fromWhs, qty, batches, BatchFlow.WriteOff, postingDate);
        if (batchError != null) throw new InvalidOperationException(batchError);

        var to   = await GetOrCreateBalanceAsync(itemCode, toWhs);
        var fifo = Valuation.Of(item.ValuationMethod) == Valuation.Fifo;

        decimal total;
        if (fifo)
        {
            // Each layer consumed at the source is reopened at the target with the same date and cost.
            total = 0m;
            var left = qty; var lastCost = item.ItemCost;
            void Reopen(DateTime received, decimal q, decimal cost)
            {
                total += q * cost;
                _db.Set<InventoryCostLayer>().Add(new InventoryCostLayer
                {
                    ItemCode = itemCode, WhsCode = toWhs, ReceivedDate = DateTime.SpecifyKind(received, DateTimeKind.Utc),
                    SourceDocType = baseDocType, SourceDocEntry = baseDocEntry, SourceDocNum = baseDocNum,
                    InitialQty = q, RemainingQty = q, UnitCost = cost, CreatedAt = DateTime.UtcNow,
                });
            }
            foreach (var layer in OpenLayers(itemCode, fromWhs))
            {
                if (left <= 0) break;
                var take = Math.Min(layer.RemainingQty, left);
                layer.RemainingQty -= take;
                left    -= take;
                lastCost = layer.UnitCost;
                Reopen(layer.ReceivedDate.ToUniversalTime(), take, layer.UnitCost);
            }
            if (left > 0) Reopen(postingDate.Date, left, lastCost);   // stock older than layering
        }
        else total = qty * item.ItemCost;

        from.OutQty += qty; from.Balance -= qty; from.UpdatedAt = DateTime.UtcNow;
        to.InQty    += qty; to.Balance   += qty; to.UpdatedAt   = DateTime.UtcNow;

        void Ledger(InventoryBalance b, decimal inQty, decimal outQty) => _db.Set<InventoryJournal>().Add(new InventoryJournal
        {
            ItemCode     = itemCode,
            WhsCode      = b.WhsCode,
            PostingDate  = postingDate,
            TransType    = transType,
            BaseDocType  = baseDocType,
            BaseDocEntry = baseDocEntry,
            BaseDocNum   = baseDocNum,
            InQty        = inQty,
            OutQty       = outQty,
            UnitCost     = total / qty,
            TransValue   = inQty > 0 ? total : -total,
            QtyBalance   = b.Balance,
            ValueBalance = fifo ? OpenLayers(itemCode, b.WhsCode).Sum(l => l.RemainingQty * l.UnitCost) : b.Balance * item.ItemCost,
            CreatedAt    = DateTime.UtcNow,
            InActive     = false,
        });
        Ledger(from, 0, qty);
        Ledger(to, qty, 0);

        await _batches.ApplyAsync(item, fromWhs, batches, BatchFlow.WriteOff, postingDate, transType, baseDocType, baseDocEntry, baseDocNum, null);
        await _batches.ApplyAsync(item, toWhs, batches, BatchFlow.ReturnIn, postingDate, transType, baseDocType, baseDocEntry, baseDocNum, null);
    }

    // Everything on hand across warehouses, including changes made earlier in this unit of work
    // (tracked rows come back with their current values; new rows aren't in the database yet).
    private async Task<decimal> OnHandAsync(string itemCode)
    {
        var set    = _db.Set<InventoryBalance>();
        var fromDb = await set.Where(b => b.ItemsCode == itemCode).ToListAsync();
        return fromDb.Union(set.Local.Where(b => b.Id == 0 && b.ItemsCode == itemCode)).Sum(b => b.Balance);
    }

    public async Task<decimal> PostOutAsync(string itemCode, string whsCode, decimal qty,
        string transType, string baseDocType, int baseDocEntry, string? baseDocNum, DateTime postingDate,
        string? cardCode = null, string? cardName = null, IReadOnlyList<BatchLine>? batches = null, bool allowExpired = false)
    {
        if (qty <= 0) return 0m;

        var item = await _db.Set<ItemsMaster>().FirstOrDefaultAsync(i => i.ItemCode == itemCode)
                   ?? throw new InvalidOperationException($"Item {itemCode} not found.");

        var outFlow = allowExpired ? BatchFlow.WriteOff : BatchFlow.Out;
        var batchError = await _batches.ValidateAsync(null, item, whsCode, qty, batches, outFlow, postingDate);
        if (batchError != null) throw new InvalidOperationException(batchError);

        var balance = await GetOrCreateBalanceAsync(itemCode, whsCode);
        var newQty  = balance.Balance - qty;

        decimal total, valueBalance;
        if (Valuation.Of(item.ValuationMethod) == Valuation.Fifo)
        {
            total = Consume(itemCode, whsCode, qty, item.ItemCost, apply: true);
            item.ItemCost = NextIssueCost(itemCode, item.ItemCost);
            valueBalance  = OpenLayers(itemCode, whsCode).Sum(l => l.RemainingQty * l.UnitCost);
        }
        else
        {
            // Moving average and standard: issues leave at the item's current cost,
            // which the movement itself doesn't change.
            total        = qty * item.ItemCost;
            valueBalance = newQty * item.ItemCost;
        }
        item.UpdatedAt = DateTime.UtcNow;

        balance.OutQty   += qty;
        balance.Balance   = newQty;
        balance.UpdatedAt = DateTime.UtcNow;

        _db.Set<InventoryJournal>().Add(new InventoryJournal
        {
            ItemCode     = itemCode,
            WhsCode      = whsCode,
            PostingDate  = postingDate,
            TransType    = transType,
            BaseDocType  = baseDocType,
            BaseDocEntry = baseDocEntry,
            BaseDocNum   = baseDocNum,
            CardCode     = cardCode,
            CardName     = cardName,
            InQty        = 0,
            OutQty       = qty,
            UnitCost     = total / qty,
            TransValue   = -total,
            QtyBalance   = newQty,
            ValueBalance = valueBalance,
            CreatedAt    = DateTime.UtcNow,
            InActive     = false,
        });
        await _batches.ApplyAsync(item, whsCode, batches, outFlow, postingDate, transType, baseDocType, baseDocEntry, baseDocNum, cardCode);
        return total;
    }

    public decimal PreviewIssueCost(string itemCode, string whsCode, decimal qty)
    {
        if (qty <= 0) return 0m;
        var item = _db.Set<ItemsMaster>().FirstOrDefault(i => i.ItemCode == itemCode);
        if (item == null) return 0m;
        return Valuation.Of(item.ValuationMethod) == Valuation.Fifo
            ? Consume(itemCode, whsCode, qty, item.ItemCost, apply: false)
            : qty * item.ItemCost;
    }

    public void RevalueLayers(string itemCode, decimal newCost)
    {
        foreach (var layer in OpenLayers(itemCode)) layer.UnitCost = newCost;
    }

    public List<InventoryCostLayer> OpenLayers(string itemCode, string? whsCode = null)
    {
        var set = _db.Set<InventoryCostLayer>();
        var fromDb = set.Where(l => l.ItemCode == itemCode && (whsCode == null || l.WhsCode == whsCode)).ToList();
        var added  = set.Local.Where(l => l.Id == 0 && l.ItemCode == itemCode && (whsCode == null || l.WhsCode == whsCode));
        return fromDb.Union(added)
            .Where(l => l.RemainingQty > 0)
            .OrderBy(l => l.ReceivedDate.ToUniversalTime()).ThenBy(l => l.Id == 0 ? int.MaxValue : l.Id)   // unsaved layers come after saved ones
            .ToList();
    }

    // Walks the warehouse's open layers oldest-first. When the layers run out (stock
    // that predates layering, or a negative-stock issue) the shortfall is valued at the
    // last layer's cost, or the item's cost if there was none.
    private decimal Consume(string itemCode, string whsCode, decimal qty, decimal fallbackCost, bool apply)
    {
        var left = qty; var total = 0m; var lastCost = fallbackCost;
        foreach (var layer in OpenLayers(itemCode, whsCode))
        {
            if (left <= 0) break;
            var take = Math.Min(layer.RemainingQty, left);
            total   += take * layer.UnitCost;
            lastCost = layer.UnitCost;
            left    -= take;
            if (apply) layer.RemainingQty -= take;
        }
        if (left > 0) total += left * lastCost;
        return total;
    }

    // The cost the next unit issued would carry: the oldest open layer across warehouses.
    private decimal NextIssueCost(string itemCode, decimal current)
    {
        var oldest = OpenLayers(itemCode).FirstOrDefault();
        return oldest?.UnitCost ?? current;
    }

    private async Task<InventoryBalance> GetOrCreateBalanceAsync(string itemCode, string whsCode)
    {
        // A row added by an earlier line of the same document isn't in the database yet.
        var balance = _db.Set<InventoryBalance>().Local
                          .FirstOrDefault(x => x.ItemsCode == itemCode && x.WhsCode == whsCode)
                      ?? await _db.Set<InventoryBalance>()
            .FirstOrDefaultAsync(x => x.ItemsCode == itemCode && x.WhsCode == whsCode);

        if (balance != null) return balance;

        balance = new InventoryBalance
        {
            ItemsCode = itemCode,
            WhsCode   = whsCode,
            CreatedAt = DateTime.UtcNow,
            InActive  = false,
        };
        _db.Set<InventoryBalance>().Add(balance);
        return balance;
    }
}
