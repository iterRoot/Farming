using KamnttraApi.Core;

namespace KamnttraApi.Modules.Administration.IntegrationServices;

public interface IIntegrationServiceRepository : IRepository<IntegrationService> { }

public class IntegrationServiceRepository : Repository<IntegrationService>, IIntegrationServiceRepository
{
    public IntegrationServiceRepository(MyDbContext context) : base(context) { }
}
