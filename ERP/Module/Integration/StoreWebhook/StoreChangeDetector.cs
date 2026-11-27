using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ItemEntity = KamnttraApi.Modules.Inventory.ItemsMaster.ItemsMaster;
using StockEntity = KamnttraApi.Modules.Sale.Inventory.Inventory;

namespace KamnttraApi.Modules.Integration.StoreWebhook;

// Finds, before a save, the items whose data the online store shows has changed: an item added or deleted, a
// change to one of StoreFields, or the store warehouse's stock balance. Every item and stock write goes through
// MyDbContext.SaveChanges (item edit / import, data import, InventoryPostingService for every stock document,
// the /Inventory controller), so this one check sees them all.
//
// Values are compared old against new rather than trusting IsModified: Repository.Update marks every column
// modified, and stock postings rewrite ItemCost / UpdatedAt on the item row, which the store doesn't show.
public static class StoreChangeDetector
{
    // What GET /ItemsMaster gives the store that it shows or filters on.
    private static readonly string[] StoreFields =
    {
        "ItemCode", "ItemName", "ItemGroup", "ItemType", "Barcode", "UomName", "SaleUom",
        "SalesItem", "Status", "SalePrice", "UnitPrice", "StockItem",
    };

    public static IReadOnlyCollection<string> Collect(DbContext db, StoreChangeSignal? signal)
    {
        if (signal == null) return Array.Empty<string>();
        try
        {
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in db.ChangeTracker.Entries<ItemEntity>())
            {
                if (e.State is EntityState.Added or EntityState.Deleted
                    || (e.State == EntityState.Modified && AnyChanged(e, StoreFields)))
                {
                    Add(codes, e, "ItemCode");
                }
            }
            foreach (var e in db.ChangeTracker.Entries<StockEntity>())
            {
                var relevant = e.State is EntityState.Added or EntityState.Deleted
                               || (e.State == EntityState.Modified && AnyChanged(e, "Balance"));
                if (relevant && (InWarehouse(e, signal.Warehouse, original: true) || InWarehouse(e, signal.Warehouse, original: false)))
                {
                    Add(codes, e, "ItemsCode");
                }
            }
            return codes;
        }
        catch (Exception)
        {
            // Never let the store notification break a save; the store's own 1-minute check catches up.
            return Array.Empty<string>();
        }
    }

    private static bool AnyChanged(EntityEntry e, params string[] fields)
    {
        foreach (var name in fields)
        {
            if (e.Metadata.FindProperty(name) == null) continue;
            var p = e.Property(name);
            if (!Equals(p.OriginalValue, p.CurrentValue)) return true;
        }
        return false;
    }

    private static bool InWarehouse(EntityEntry e, string? warehouse, bool original)
    {
        if (warehouse == null) return true;
        var p = e.Property("WhsCode");
        var whs = (original && e.State != EntityState.Added ? p.OriginalValue : p.CurrentValue) as string;
        return whs != null && string.Equals(whs.Trim(), warehouse, StringComparison.OrdinalIgnoreCase);
    }

    // The code as it was and as it is (a renamed item is reported under both).
    private static void Add(HashSet<string> codes, EntityEntry e, string field)
    {
        var p = e.Property(field);
        if (e.State != EntityState.Added && p.OriginalValue is string before && before.Trim().Length > 0) codes.Add(before.Trim());
        if (e.State != EntityState.Deleted && p.CurrentValue is string now && now.Trim().Length > 0) codes.Add(now.Trim());
    }
}
