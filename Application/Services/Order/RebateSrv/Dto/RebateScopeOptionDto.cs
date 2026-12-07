using Entities.Entities;

namespace Application.Services.Order.RebateSrv.Dto
{
    public class RebateScopeOptionDto
    {
        public VenueRebateScopeEnum ScopeType { get; set; }
        public long? ScopeId { get; set; }
        public string Name { get; set; }
        public string ServiceName { get; set; }
    }
}
