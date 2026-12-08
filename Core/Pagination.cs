namespace KamnttraApi.Core;

public class PaginationResponse
{
    public int PageSize { get; set; }
    public int CurrentPage { get; set; }
    public int TotalItems { get; set; }
}