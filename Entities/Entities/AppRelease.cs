using System;
using System.ComponentModel.DataAnnotations;

namespace Entities.Entities;

public sealed class AppRelease
{
    public long Id { get; set; }
    [Required, MaxLength(16)] public string Platform { get; set; }
    [Required, MaxLength(48)] public string VersionName { get; set; }
    public int? VersionCode { get; set; }
    [MaxLength(2048)] public string DownloadUrl { get; set; }
    public string Features { get; set; }
    public string Improvements { get; set; }
    public string Fixes { get; set; }
    public DateTime? PublishedAt { get; set; }
    [ConcurrencyCheck] public int Revision { get; set; }
}
