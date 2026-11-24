using Application.Common.Dto.Input;
using Application.Services.ServiceCatalogSrvs.AssistanceQuestionnaireSrv.Iface;

namespace Application.Services.ServiceCatalogSrvs.AssistanceQuestionnaireSrv.Dto
{
    public class AssistanceQuestionnaireInputDto : BaseInputDto, IAssistanceQuestionnaireSearchFields
    {
        public long? AssistanceId { get; set; }
    }
}
