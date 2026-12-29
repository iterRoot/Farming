using KamnttraApi.Modules.Financials.GLAccountDetermination;
using KamnttraApi.Modules.Financials.JournalEntry;
using KamnttraApi.Modules.Inventory.ItemsMaster;
using KamnttraApi.Modules.InventoryManagement.InventoryJournal;
using BPEntity = KamnttraApi.Modules.BusinessPartners.BusinessPartnersMaster.BusinessPartnersMaster;

namespace KamnttraApi.Modules.PurchaseAP.GoodsReceiptPO;

public interface IGoodsReceiptPOJournalService
{
    JournalEntry CreateJournalEntry(GoodsReceiptPO receipt, BPEntity vendor);
}

public class GoodsReceiptPOJournalService : IGoodsReceiptPOJournalService
{
    private readonly MyDbContext _db;

    private readonly GLAccountResolver _resolver;

    public GoodsReceiptPOJournalService(MyDbContext db, GLAccountResolver resolver)
    {
        _db = db;
        _resolver = resolver;
    }

    public JournalEntry CreateJournalEntry(GoodsReceiptPO receipt, BPEntity vendor)
    {
        var gl = _db.Set<GLAccountDetermination>().FirstOrDefault()
                 ?? throw new InvalidOperationException(
                     "GL Account Determination (KGLD) not configured. " +
                     "Go to Administration → GL Account Determination and add " +
                     "InventoryAccount and InventoryOffset.");

        var inventoryCode = gl.InventoryAccount;
        var offsetCode    = gl.InventoryOffset;

        if (string.IsNullOrWhiteSpace(inventoryCode))
            throw new InvalidOperationException(
                "Inventory account not set in GL Account Determination (KGLD).");
        if (string.IsNullOrWhiteSpace(offsetCode))
            throw new InvalidOperationException(
                "Inventory Offset (GR/IR clearing) account not set in GL Account Determination (KGLD).");

        // A Goods Receipt PO capitalises the goods at cost (net of tax).
        // Tax is not recognised here — it is posted when the AP invoice arrives.
        var goodsValue = receipt.Total - receipt.TaxAmount;

        if (goodsValue <= 0)
            throw new InvalidOperationException(
                $"Cannot post Goods Receipt PO {receipt.DocNum}: goods value is {goodsValue}");

        // Standard-cost items are carried at their standard: what was paid above (or below)
        // it is a price difference, not inventory.
        // Each line is valued at its net unit cost (after line and header discounts), the same cost the
        // stock ledger receives it at, and its share of the goods value is weighed by its net line value.
        var lines     = receipt.Lines.ToList();
        var unitCosts = PurchaseLineCost.UnitCosts(goodsValue, lines.Select(l => (l.Quantity, l.Price, l.Total)).ToList());
        var weights   = lines.Select(l => Math.Max(0m, PurchaseLineCost.LineValue(l.Quantity, l.Price, l.Total))).ToList();
        var codes = lines.Select(l => l.ItemCode).Where(c => c != null).Distinct().ToList();
        var stdItems = _db.Set<ItemsMaster>()
            .Where(i => codes.Contains(i.ItemCode)).AsEnumerable().Where(PurchaseLineAccounts.IsStocked)
            .ToDictionary(i => i.ItemCode, i => (i.ValuationMethod, i.ItemCost));
        var variance = Math.Round(lines.Select((l, i) =>
            l.ItemCode != null && stdItems.TryGetValue(l.ItemCode, out var it)
            && Valuation.Of(it.ValuationMethod) == Valuation.Standard && it.ItemCost > 0
                ? (unitCosts[i] - it.ItemCost) * l.Quantity
                : 0m).Sum(), 2);
        // Lines copied from an AP Reserve Invoice were already put on GR/IR by that invoice, at its
        // price. Clear exactly that, so nothing is left in GR/IR when this receipt's value differs;
        // the gap is a price difference. (Inventory stays at this receipt's value, as the stock
        // ledger records it.)
        var accounts   = new PurchaseLineAccounts(_db, _resolver);
        var reserved   = accounts.ReserveUnitValues(receipt.Lines
            .Where(l => PurchaseLineAccounts.IsFromReserveInvoice(l.BaseEntry, l.BaseType)).Select(l => l.BaseEntry));
        var weightSum  = weights.Sum();

        // Services and non-stock items don't go into stock. A reserve invoice posts them straight to
        // Purchase Expense, so receiving them afterwards has nothing left to record.
        bool AlreadyExpensed(GoodsReceiptPOLine l) =>
            PurchaseLineAccounts.IsFromReserveInvoice(l.BaseEntry, l.BaseType) && l.ItemCode != null && !stdItems.ContainsKey(l.ItemCode);
        var skippedWeight = lines.Select((l, i) => AlreadyExpensed(l) ? weights[i] : 0m).Sum();
        if (skippedWeight > 0)
        {
            goodsValue -= Math.Round(goodsValue * skippedWeight / weightSum, 2);
            weightSum  -= skippedWeight;
            if (weightSum <= 0)
                throw new InvalidOperationException(
                    $"Cannot post Goods Receipt PO {receipt.DocNum}: it only has services that were already expensed by their A/P Reserve Invoice.");
        }
        var expensed   = accounts.NonStockShare(gl, goodsValue,
            lines.Select((l, i) => (l.ItemCode, Weight: AlreadyExpensed(l) ? 0m : weights[i])));
        var stockValue = goodsValue - variance - expensed.Sum(e => e.Amount);   // what goes into Inventory
        var reserveGap = 0m;
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (AlreadyExpensed(l) || !PurchaseLineAccounts.IsFromReserveInvoice(l.BaseEntry, l.BaseType)) continue;
            var invoiced = PurchaseLineAccounts.ClearingValueOf(reserved, l.BaseEntry, l.ItemCode, l.Quantity);
            if (invoiced == null || weightSum <= 0) continue;
            reserveGap += Math.Round(goodsValue * weights[i] / weightSum, 2) - invoiced.Value;
        }
        var clearingValue = goodsValue - reserveGap;     // what GR/IR is credited with
        var priceDiff     = variance - reserveGap;       // Dr when positive, Cr when negative

        if (priceDiff != 0 && string.IsNullOrWhiteSpace(gl.PriceDifference))
            throw new InvalidOperationException(
                "Price Difference account is not set in GL Account Determination (KGLD); standard-cost receipts " +
                "and receipts priced differently from their AP Reserve Invoice need it.");

        var postingDate = receipt.PostingDate ?? receipt.DocDate ?? DateTime.UtcNow;

        var je = new JournalEntry
        {
            JrnlNo          = JournalEntryNumberService.Next(_db, postingDate),
            TransDate       = postingDate,
            DueDate         = postingDate,
            DocDate         = receipt.DocDate ?? postingDate,
            RefNo           = receipt.DocNum,
            Memo            = $"Goods Receipt PO {receipt.DocNum} - {vendor.CardName}",
            TransType       = "GRPO",
            BaseDocEntry    = receipt.Id,
            BaseDocType     = "KGRP",
            Currency        = "USD",
            ExchangeRate    = 1,
            TotalDebit      = 0,
            TotalCredit     = 0,
            TotalFC         = 0,
            TotalLC         = 0,
            Status          = "O",
            IsAutoGenerated = true,
            VersionNum      = 1,
            CreatedAt       = DateTime.UtcNow,
            InActive        = false,
        };

        int lineNum = 1;

        // Dr Purchase Expense — services and non-stock items, which don't go into stock
        PurchaseLineAccounts.AddLines(je, expensed, debit: true, ref lineNum, receipt.DocNum);

        // Dr Inventory — goods received into stock, at cost
        if (stockValue != 0) je.Lines.Add(new JournalEntryLine
        {
            LineNum     = lineNum++,
            AccountCode = inventoryCode,
            AccountName = "Inventory",
            CardCode    = null,
            CardName    = null,
            Debit       = stockValue,
            Credit      = 0,
            DebitLC     = stockValue,
            CreditLC    = 0,
            DebitFC     = 0,
            CreditFC    = 0,
            LineMemo    = $"Inventory received — {receipt.DocNum}",
            TaxAmount   = 0,
            CreatedAt   = DateTime.UtcNow,
            InActive    = false,
        });

        // Price difference: standard-cost items (Dr when paid above standard, Cr when below), and
        // lines from a reserve invoice priced differently here (Dr when the invoice was higher).
        if (priceDiff != 0)
        {
            je.Lines.Add(new JournalEntryLine
            {
                LineNum     = lineNum++,
                AccountCode = gl.PriceDifference!,
                AccountName = "Price Difference",
                Debit       = priceDiff > 0 ? priceDiff : 0,
                Credit      = priceDiff < 0 ? -priceDiff : 0,
                DebitLC     = priceDiff > 0 ? priceDiff : 0,
                CreditLC    = priceDiff < 0 ? -priceDiff : 0,
                DebitFC     = 0,
                CreditFC    = 0,
                LineMemo    = $"Price difference — {receipt.DocNum}",
                TaxAmount   = 0,
                CreatedAt   = DateTime.UtcNow,
                InActive    = false,
            });
        }

        // Cr Inventory Offset — GR/IR clearing (goods received, not yet invoiced)
        je.Lines.Add(new JournalEntryLine
        {
            LineNum     = lineNum++,
            AccountCode = offsetCode,
            AccountName = "GR/IR Clearing",
            CardCode    = vendor.Code,
            CardName    = vendor.CardName,
            Debit       = 0,
            Credit      = clearingValue,
            DebitLC     = 0,
            CreditLC    = clearingValue,
            DebitFC     = 0,
            CreditFC    = 0,
            LineMemo    = $"GR/IR clearing — {receipt.DocNum}",
            TaxAmount   = 0,
            CreatedAt   = DateTime.UtcNow,
            InActive    = false,
        });

        // Inventory is debited on each line's item-group account when an override is set.
        GLAccountResolver.SplitLine(je, l => l.AccountName == "Inventory",
            _resolver.SplitByItemGroup("InventoryAccount", inventoryCode, stockValue, lines
                .Select((l, i) => (l.ItemCode, Weight: weights[i]))
                .Where(x => x.ItemCode != null && stdItems.ContainsKey(x.ItemCode))));

        var totalDr = je.Lines.Sum(l => l.Debit);
        var totalCr = je.Lines.Sum(l => l.Credit);
        if (Math.Abs(totalDr - totalCr) > 0.01m)
            throw new InvalidOperationException(
                $"Journal entry unbalanced: Dr={totalDr:N2} Cr={totalCr:N2} for {receipt.DocNum}.");

        je.TotalDebit  = totalDr;
        je.TotalCredit = totalCr;
        je.TotalLC     = totalDr;
        je.TotalFC     = 0;

        _db.Set<JournalEntry>().Add(je);
        return je;
    }
}
