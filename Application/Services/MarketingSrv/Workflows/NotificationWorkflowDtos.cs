using Entities.Entities.NotificationWorkflowField;
using System;

namespace Application.Services.MarketingSrv.Workflows
{
    public class TrainingSessionInput
    {
        public int SessionNumber { get; set; }
        public DateTime ScheduledAt { get; set; }
        public bool Completed { get; set; }
        public bool Cancelled { get; set; }
    }
    public class StayEventInput
    {
        public PansionStayEventKind Kind { get; set; }
        public string Text { get; set; }
        public long? PictureId { get; set; }
    }
    public class DeliveryResolutionInput
    {
        public DateTime ReportedAt { get; set; }
        public string Result { get; set; }
    }
    public class StayEventVDto
    {
        public long Id { get; set; }
        public long ReserveId { get; set; }
        public string PetName { get; set; }
        public string VenueName { get; set; }
        public PansionStayEventKind Kind { get; set; }
        public DateTime ReportDate { get; set; }
        public string Text { get; set; }
        public long? PictureId { get; set; }
        public string PictureUrl { get; set; }
        public string PictureGuidName { get; set; }
        public string PictureExtension { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
