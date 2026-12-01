using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaFiscalYearDto
    {
        public int YearId { get; set; }
        public string Name { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public bool Closed { get; set; }
    }

    public sealed class HesabfaHistoryYearDto
    {
        public HesabfaConnectionDto Connection { get; set; }
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public int Days => (ToDate - FromDate).Days + 1;
    }

    public sealed class HesabfaHistoryPreviewDto
    {
        public bool IncludeOpeningBalances { get; set; }
        public List<HesabfaHistoryYearDto> Years { get; set; } = new();
        public int TotalDays => Years.Sum(x => x.Days);
    }

    public sealed class HesabfaHistoryProgressDto
    {
        public string RunId { get; set; }
        public string JobId { get; set; }
        public string Status { get; set; }
        public int TotalYears { get; set; }
        public int CompletedYears { get; set; }
        public int TotalDays { get; set; }
        public int CompletedDays { get; set; }
        public int? CurrentYearId { get; set; }
        public DateTime? CurrentDate { get; set; }
        public string LastError { get; set; }
        public DateTime QueuedAtUtc { get; set; }
        public DateTime? StartedAtUtc { get; set; }
        public DateTime? FinishedAtUtc { get; set; }
    }
}
