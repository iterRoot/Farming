using System.ComponentModel.DataAnnotations;

namespace KamnttraApi.Modules.Financials.ReverseTransactions;

// One reversal: the opposite journal entry and the entry it cancels.
public class ReverseTransactionResponse
{
    public int       Id               { get; set; }   // the reversing entry
    public string    ReversalJrnlNo   { get; set; } = null!;
    public DateTime  ReversalDate     { get; set; }
    public string    ReversalStatus   { get; set; } = null!;
    public string?   Memo             { get; set; }
    public int       OriginalId       { get; set; }
    public string    OriginalJrnlNo   { get; set; } = null!;
    public DateTime  OriginalDate     { get; set; }
    public decimal   Amount           { get; set; }   // total of the original entry
    public string    Currency         { get; set; } = null!;
}

public class ReverseTransactionDetail : ReverseTransactionResponse
{
    public List<ReverseTransactionLine> Lines { get; set; } = new();
}

public class ReverseTransactionLine
{
    public int      LineNum     { get; set; }
    public string   AccountCode { get; set; } = null!;
    public string   AccountName { get; set; } = null!;
    public decimal  Debit       { get; set; }
    public decimal  Credit      { get; set; }
    public string?  LineMemo    { get; set; }
}

// A journal entry that can still be reversed.
public class ReversibleEntryResponse
{
    public int      Id        { get; set; }
    public string   JrnlNo    { get; set; } = null!;
    public DateTime TransDate { get; set; }
    public string?  Memo      { get; set; }
    public string?  RefNo     { get; set; }
    public decimal  Amount    { get; set; }
    public string   Currency  { get; set; } = null!;
}

public class ReverseTransactionRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose the journal entry to reverse.")]
    public int JournalEntryId { get; set; }

    /// <summary>Date of the reversing entry. Defaults to today.</summary>
    public DateTime ReversalDate { get; set; } = DateTime.UtcNow.Date;

    [StringLength(200)]
    public string? Reason { get; set; }
}
