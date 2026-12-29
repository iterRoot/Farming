
// ═══════════════════════════════════════════════════════════════
// Mapper.cs
// ═══════════════════════════════════════════════════════════════
using AutoMapper;

namespace KamnttraApi.Modules.Inventory.DutyGroups;

public class DutyGroupMapper : Profile
{
    public DutyGroupMapper()
    {
        CreateMap<DutyGroup, DutyGroupResponse>()
            .ForMember(d => d.CustomsAllocationAccountName, opt => opt.Ignore())
            .ForMember(d => d.CustomsExpenseAccountName,    opt => opt.Ignore());
        CreateMap<DutyGroupRequest, DutyGroup>()
            .ForMember(d => d.Id,        opt => opt.Ignore())
            .ForMember(d => d.CreatedAt, opt => opt.Ignore())
            .ForMember(d => d.UpdatedAt, opt => opt.Ignore())
            .ForMember(d => d.InActive,  opt => opt.Ignore());
    }
}
