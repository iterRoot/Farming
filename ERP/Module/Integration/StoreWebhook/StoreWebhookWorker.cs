using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KamnttraApi.Modules.Integration.StoreWebhook;

// Tells the online store (E-commerceBackend) that items it sells changed, so it re-reads /ItemsMaster and
// /Inventory right away instead of at its next 1-minute check. The webhook carries no data the store trusts:
// the store always re-reads the ERP, so a late, repeated or rolled-back notification is harmless.
//
// POST {StoreWebhook:Url}
//   {"event":"items.changed","id":"…","sentAt":"…","warehouse":"<StoreWebhook:Warehouse, or null>","itemCodes":[…]}
//   X-Kamnttra-Timestamp: Unix seconds
//   X-Kamnttra-Signature: sha256=<hex HMAC-SHA256(StoreWebhook:Secret, timestamp + "." + body)>
// The secret lives in user-secrets (dev) or the StoreWebhook__Secret env var (prod) — never in appsettings.
public sealed class StoreWebhookWorker : BackgroundService
{
    // Waits after a change so a burst (an import, a document saved in several steps) becomes one call and
    // the transaction around it has committed before the store reads the ERP.
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan[] RetryAfter = { TimeSpan.Zero, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30) };

    private readonly StoreChangeSignal _signal;
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _config;
    private readonly ILogger<StoreWebhookWorker> _log;

    public StoreWebhookWorker(StoreChangeSignal signal, IHttpClientFactory http, IConfiguration config, ILogger<StoreWebhookWorker> log)
    {
        _signal = signal;
        _http   = http;
        _config = config;
        _log    = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var url    = _config["StoreWebhook:Url"]?.Trim();
        var secret = _config["StoreWebhook:Secret"];
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(secret))
        {
            _log.LogInformation("Store webhook is off: set StoreWebhook:Url and StoreWebhook:Secret to notify the online store of item changes.");
            return;
        }
        _log.LogInformation("Store webhook on: item and {Warehouse} stock changes are sent to {Url}", _signal.Warehouse ?? "every warehouse's", url);

        while (!stop.IsCancellationRequested)
        {
            try
            {
                await _signal.WaitAsync(stop);
                await Task.Delay(Settle, stop);
                var codes = _signal.Drain();
                if (codes.Count > 0) await SendAsync(url, secret, codes, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogWarning(ex, "Store webhook could not run."); }
        }
    }

    private async Task SendAsync(string url, string secret, List<string> codes, CancellationToken stop)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            @event    = "items.changed",
            id        = Guid.NewGuid().ToString("N"),
            sentAt    = DateTime.UtcNow.ToString("o"),
            warehouse = _signal.Warehouse,
            itemCodes = codes,
        });
        var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);

        foreach (var wait in RetryAfter)
        {
            if (wait > TimeSpan.Zero) await Task.Delay(wait, stop);
            try
            {
                var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body) };
                req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                req.Headers.Add("X-Kamnttra-Timestamp", timestamp);
                req.Headers.Add("X-Kamnttra-Signature", "sha256=" + Sign(secret, timestamp, body));
                using var res = await client.SendAsync(req, stop);
                if (res.IsSuccessStatusCode)
                {
                    _log.LogInformation("Store webhook sent: {Count} item(s) changed ({Codes})", codes.Count, Preview(codes));
                    return;
                }
                _log.LogWarning("Store webhook answered {Status}", (int)res.StatusCode);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { throw; }
            catch (Exception ex) { _log.LogWarning("Store webhook failed: {Message}", ex.Message); }
        }
        _log.LogWarning("Store webhook gave up for {Count} item(s); the store's own 1-minute check will pick the change up.", codes.Count);
    }

    // Lower-case hex HMAC-SHA256 of timestamp + "." + body.
    public static string Sign(string secret, string timestamp, byte[] body)
    {
        var prefix  = Encoding.UTF8.GetBytes(timestamp + ".");
        var message = new byte[prefix.Length + body.Length];
        prefix.CopyTo(message, 0);
        body.CopyTo(message, prefix.Length);
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), message));
    }

    private static string Preview(List<string> codes) =>
        codes.Count <= 10 ? string.Join(", ", codes) : string.Join(", ", codes.GetRange(0, 10)) + ", …";
}
