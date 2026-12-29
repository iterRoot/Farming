using AutoMapper;

namespace KamnttraApi.Modules.PurchaseAP.LandingCost;

// Landed Cost responses carry figures worked out from the receipts (factors, footer totals,
// problems), so LandingCostController builds them itself; nothing is mapped here any more.
public class LandedCostMapper : Profile
{
}
