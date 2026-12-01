using Application.Common.Dto.Field;

namespace Application.Services.ServiceCatalogSrvs.AssistanceQuestionnaireSrv.Dto
{
    public class AssistanceQuestionnaireDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public int Priority { get; set; }
        public bool Active { get; set; }
        public long AssistanceId { get; set; }
    }
}
