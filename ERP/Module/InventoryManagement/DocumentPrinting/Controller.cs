using System.Security.Claims;
using KamnttraApi.Core;
using Microsoft.AspNetCore.Mvc;

namespace KamnttraApi.Modules.Inventory.DocumentPrinting;

// ═══════════════════════════════════════════════════════════════
// DOCUMENT PRINTING  (route: /DocumentPrinting)
// GET    /DocumentPrinting        → print jobs, newest first (filter: documentType, documentId, status, from, to, take)
// GET    /DocumentPrinting/{id}   → one job
// POST   /DocumentPrinting        → queue a print job
// PUT    /DocumentPrinting/{id}   → change copies / printer / layout / remarks and move the status on
// DELETE /DocumentPrinting/{id}   → remove a job that never printed (a Printed job is history and stays)
//
// Status:  Queued → Printed | Failed | Cancelled      Failed → Queued | Cancelled      Printed and Cancelled are final.
// The job records the request and its outcome; the actual printing is done by whatever picks the queued jobs up.
// ═══════════════════════════════════════════════════════════════
[ApiController]
[Route("[controller]")]
public class DocumentPrintingController : ControllerBase
{
    private static readonly string[] DocumentTypes =
    {
        "Delivery", "Return", "ARInvoice", "ARCreditNote",
        "GoodsReceiptPO", "GoodsReturn", "GoodsReceipt", "GoodsIssue", "PickList",
    };

    // current status → statuses it may move to (staying put is always allowed while it isn't final)
    private static readonly Dictionary<string, string[]> Moves = new()
    {
        ["Queued"]    = new[] { "Queued", "Printed", "Failed", "Cancelled" },
        ["Failed"]    = new[] { "Failed", "Queued", "Cancelled" },
        ["Printed"]   = Array.Empty<string>(),
        ["Cancelled"] = Array.Empty<string>(),
    };

    private readonly IDocumentPrintJobRepository _repo;
    public DocumentPrintingController(IDocumentPrintJobRepository repo) => _repo = repo;

    private static DocumentPrintJobResponse ToResponse(DocumentPrintJob x) => new()
    {
        Id = x.Id, DocumentType = x.DocumentType, DocumentId = x.DocumentId, DocNumber = x.DocNumber,
        Copies = x.Copies, PrinterName = x.PrinterName, LayoutName = x.LayoutName, Status = x.Status,
        RequestedBy = x.RequestedBy, PrintedAt = x.PrintedAt, Remarks = x.Remarks,
        CreatedAt = x.CreatedAt, UpdatedAt = x.UpdatedAt,
    };

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ── GET /DocumentPrinting ──────────────────────────────────
    [HttpGet]
    public IActionResult GetAll(
        [FromQuery] string?   documentType = null,
        [FromQuery] int?      documentId   = null,
        [FromQuery] string?   status       = null,
        [FromQuery] DateTime? from         = null,
        [FromQuery] DateTime? to           = null,
        [FromQuery] int       take         = 200)
    {
        var q = _repo.GetAll();
        if (!string.IsNullOrWhiteSpace(documentType)) q = q.Where(x => x.DocumentType == documentType);
        if (documentId != null)                       q = q.Where(x => x.DocumentId == documentId);
        if (!string.IsNullOrWhiteSpace(status))       q = q.Where(x => x.Status == status);
        if (from != null) q = q.Where(x => x.CreatedAt >= DateTime.SpecifyKind(from.Value.Date, DateTimeKind.Utc));
        if (to != null)   q = q.Where(x => x.CreatedAt <  DateTime.SpecifyKind(to.Value.Date.AddDays(1), DateTimeKind.Utc));

        var list = q.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(Math.Clamp(take, 1, 500)).ToList();
        return Ok(list.Select(ToResponse).ToList());
    }

    // ── GET /DocumentPrinting/{id} ─────────────────────────────
    [HttpGet("{id:int}")]
    public IActionResult GetById(int id)
    {
        var e = _repo.GetSingle(x => x.Id == id);
        return e == null ? NotFound($"Print job {id} not found") : Ok(ToResponse(e));
    }

    // ── POST /DocumentPrinting ─────────────────────────────────
    [HttpPost]
    public IActionResult Create([FromBody] DocumentPrintJobCreateRequest dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (!DocumentTypes.Contains(dto.DocumentType))
            return BadRequest($"Document type must be one of: {string.Join(", ", DocumentTypes)}.");

        var e = new DocumentPrintJob
        {
            DocumentType = dto.DocumentType,
            DocumentId   = dto.DocumentId,
            DocNumber    = Clean(dto.DocNumber),
            Copies       = dto.Copies,
            PrinterName  = Clean(dto.PrinterName),
            LayoutName   = Clean(dto.LayoutName),
            Status       = "Queued",
            RequestedBy  = User.FindFirst(ClaimTypes.Name)?.Value,
            Remarks      = Clean(dto.Remarks),
            CreatedAt    = DateTime.UtcNow,
            InActive     = false,
        };
        _repo.Add(e);
        _repo.Commit();
        return CreatedAtAction(nameof(GetById), new { id = e.Id }, ToResponse(e));
    }

    // ── PUT /DocumentPrinting/{id} ─────────────────────────────
    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] DocumentPrintJobUpdateRequest dto)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var e = _repo.GetSingle(x => x.Id == id);
        if (e == null) return NotFound($"Print job {id} not found");

        if (!Moves.TryGetValue(e.Status, out var allowed) || allowed.Length == 0)
            return BadRequest($"A {e.Status} print job can't be changed. Queue a new job instead.");
        if (!allowed.Contains(dto.Status))
            return BadRequest($"A {e.Status} print job can move to: {string.Join(", ", allowed)}.");

        e.Copies      = dto.Copies;
        e.PrinterName = Clean(dto.PrinterName);
        e.LayoutName  = Clean(dto.LayoutName);
        e.Remarks     = Clean(dto.Remarks);
        if (dto.Status == "Printed" && e.Status != "Printed") e.PrintedAt = DateTime.UtcNow;
        e.Status      = dto.Status;
        e.UpdatedAt   = DateTime.UtcNow;

        _repo.Update(e);
        _repo.Commit();
        return Ok(ToResponse(e));
    }

    // ── DELETE /DocumentPrinting/{id} ──────────────────────────
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
    {
        var e = _repo.GetSingle(x => x.Id == id);
        if (e == null) return NotFound($"Print job {id} not found");
        if (e.Status == "Printed")
            return Conflict("A printed job is part of the document's print history and can't be deleted.");

        _repo.Remove(e);
        _repo.Commit();
        return NoContent();
    }
}
