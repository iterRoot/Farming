namespace KamnttraApi.Modules.PurchaseAP;

// ═══════════════════════════════════════════════════════════════
// PURCHASE LINE COST
//
// What a purchase line's goods really cost, net of discounts: the
// value stock comes in at. Documents used to hand the inventory
// posting the line's list Price, while their journal entry debited
// Inventory with the discounted amount, so the item's moving-average
// cost and the G/L disagreed (a 3.68 item bought at 75.26% off went
// into stock at 3.68 while Inventory was debited 0.91).
//
// The journal entry shares the document's net value (total less tax,
// so the header discount is already in it) across the lines by each
// line's value. Stock is valued the same way here, so the two agree.
// ═══════════════════════════════════════════════════════════════
public static class PurchaseLineCost
{
    /// <summary>
    /// The line's value after its own discount: its Total when it has one, else Quantity × Price
    /// (the line then carries no discount the server can see).
    /// </summary>
    public static decimal LineValue(decimal quantity, decimal price, decimal total) =>
        total != 0 ? total : quantity * price;

    /// <summary>
    /// The net unit cost of each line, in the order given: <paramref name="net"/> (the document's
    /// total less tax) shared across the lines by <see cref="LineValue"/>, divided by the line's
    /// quantity. A document with no header discount gives each line its own Total ÷ Quantity.
    /// When the lines have nothing to weigh by, each line falls back to its own value ÷ quantity.
    /// </summary>
    public static decimal[] UnitCosts(decimal net, IReadOnlyList<(decimal Quantity, decimal Price, decimal Total)> lines)
    {
        var values = lines.Select(l => LineValue(l.Quantity, l.Price, l.Total)).ToArray();
        var sum    = values.Where(v => v > 0).Sum();

        var result = new decimal[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            var qty = lines[i].Quantity;
            if (qty <= 0) continue;
            var value = values[i] > 0 ? values[i] : 0m;
            result[i] = sum > 0 && net > 0
                ? net * value / sum / qty
                : value / qty;
        }
        return result;
    }
}
