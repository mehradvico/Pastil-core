using Application.Common.Dto.Field;
using Application.Services.ServiceCatalogSrvs.AssistanceSrv.Dto;

namespace Application.Services.ServiceCatalogSrvs.AssistanceQuestionnaireSrv.Dto
{
    public class AssistanceQuestionnaireVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public int Priority { get; set; }
        public bool Active { get; set; }
        public long AssistanceId { get; set; }
        public AssistanceVDto Assistance { get; set; }
    }
}
