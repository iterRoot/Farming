using KamnttraApi.Core;

namespace KamnttraApi.Modules.Inventory.DocumentPrinting;

public interface IDocumentPrintJobRepository : IRepository<DocumentPrintJob> { }

public class DocumentPrintJobRepository : Repository<DocumentPrintJob>, IDocumentPrintJobRepository
{
    public DocumentPrintJobRepository(MyDbContext context) : base(context) { }
}
