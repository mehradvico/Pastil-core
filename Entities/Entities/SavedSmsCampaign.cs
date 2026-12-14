using System;

namespace Entities.Entities;

public sealed class SavedSmsCampaign
{
    public Guid Id { get; set; }
    public string Title { get; set; }
    public string Body { get; set; }
    public long? PetTypeId { get; set; }
    public DateTime? SendDate { get; set; }
    public int RecurrenceType { get; set; }
    public DateTime ScheduleCursor { get; set; }
    public DateTime? LastScheduledAt { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public int Revision { get; set; }
}
