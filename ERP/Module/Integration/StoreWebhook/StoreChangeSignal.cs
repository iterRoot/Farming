using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KamnttraApi.Modules.Integration.StoreWebhook;

// Hand-off from MyDbContext.SaveChanges to StoreWebhookWorker: the item codes whose store-visible data changed
// since the worker last sent. Singleton; registered in Program.cs (its name must not end in "Service", or
// Core/Injection.cs would also register it as scoped).
public sealed class StoreChangeSignal
{
    private readonly object _gate = new();
    private readonly HashSet<string> _codes = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _wake = new(0, 1);

    public StoreChangeSignal(string? warehouse)
    {
        Warehouse = string.IsNullOrWhiteSpace(warehouse) ? null : warehouse.Trim();
    }

    // The warehouse the online store sells from (StoreWebhook:Warehouse): only its stock changes are reported.
    // Null when not set: stock changes in every warehouse are reported, and the store's check sorts them out.
    public string? Warehouse { get; }

    public void Raise(IReadOnlyCollection<string> codes)
    {
        if (codes.Count == 0) return;
        lock (_gate)
        {
            foreach (var c in codes) _codes.Add(c);
        }
        try { _wake.Release(); }
        catch (SemaphoreFullException) { /* the worker is already due to wake */ }
    }

    public Task WaitAsync(CancellationToken stop) => _wake.WaitAsync(stop);

    // The codes raised since the last call, and forgets them.
    public List<string> Drain()
    {
        lock (_gate)
        {
            var codes = _codes.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
            _codes.Clear();
            return codes;
        }
    }
}
