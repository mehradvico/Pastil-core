using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaConnectionDto
    {
        public bool Enabled { get; set; }
        public bool AutoSync { get; set; }
        public int YearId { get; set; }
        public string YearName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public bool Closed { get; set; }
        public string Currency { get; set; }
        public string SourceCurrency => "IRT";
        public decimal AmountMultiplier => Currency == "IRR" ? 10m : 1m;
    }

    public sealed class HesabfaLedgerLine
    {
        public string Account { get; set; }
        public string ContactKey { get; set; }
        public string Service { get; set; }
        public string Source { get; set; }
        // Positive = debit, negative = credit; amounts in Toman, including legitimate negative shares.
        public decimal SignedAmount { get; set; }
    }

    public sealed class HesabfaDayPreviewDto
    {
        public DateTime Date { get; set; }
        public string Currency => "IRT";
        public int SourceCount { get; set; }
        public List<HesabfaLedgerLine> Lines { get; set; } = new();
        public decimal Debit => Lines.Where(x => x.SignedAmount > 0).Sum(x => x.SignedAmount);
        public decimal Credit => -Lines.Where(x => x.SignedAmount < 0).Sum(x => x.SignedAmount);
        public bool Balanced => Debit == Credit;
    }

    public sealed class HesabfaSyncRequest
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
    }

    public sealed class HesabfaSyncResultDto
    {
        public string JobId { get; set; }
        public string RunId { get; set; }
        public string Message { get; set; }
    }
}
