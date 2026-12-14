using Application.Services.ProductSrvs.AiProductMatchSrv.Dto;
using System;
using System.Collections.Concurrent;

namespace Application.Services.ProductSrvs.AiProductMatchSrv
{
    public class AiProductMatchJobState
    {
        public string JobId { get; set; }
        public long StoreId { get; init; }
        public bool IsVeterinaryImport { get; init; }
        public string Status { get; set; }
        public int TotalBatches { get; set; }
        public int CompletedBatches { get; set; }
        public AiProductMatchAnalyzeResultDto Result { get; set; }
        public string ErrorMessage { get; set; }
        public int ErrorCode { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }

    public interface IAiProductMatchJobStore
    {
        AiProductMatchJobState Create(int totalBatches, long storeId = 0, bool isVeterinaryImport = false);
        void ReportProgress(string jobId, int completedBatches);
        void Complete(string jobId, AiProductMatchAnalyzeResultDto result);
        void Fail(string jobId, string errorMessage, int errorCode);
        AiProductMatchJobState Get(string jobId);
    }

    public class AiProductMatchJobStore : IAiProductMatchJobStore
    {
        private static readonly TimeSpan JobTtl = TimeSpan.FromMinutes(15);
        private readonly ConcurrentDictionary<string, AiProductMatchJobState> _jobs = new();

        public AiProductMatchJobState Create(int totalBatches, long storeId = 0, bool isVeterinaryImport = false)
        {
            Prune();
            var job = new AiProductMatchJobState
            {
                JobId = Guid.NewGuid().ToString("N"),
                StoreId = storeId,
                IsVeterinaryImport = isVeterinaryImport,
                Status = "processing",
                TotalBatches = totalBatches,
                CreatedAtUtc = DateTime.UtcNow
            };
            _jobs[job.JobId] = job;
            return job;
        }

        public void ReportProgress(string jobId, int completedBatches)
        {
            if (_jobs.TryGetValue(jobId, out var job))
                job.CompletedBatches = completedBatches;
        }

        public void Complete(string jobId, AiProductMatchAnalyzeResultDto result)
        {
            if (!_jobs.TryGetValue(jobId, out var job))
                return;

            job.Result = result;
            job.CompletedBatches = job.TotalBatches;
            job.Status = "completed";
        }

        public void Fail(string jobId, string errorMessage, int errorCode)
        {
            if (!_jobs.TryGetValue(jobId, out var job))
                return;

            job.ErrorMessage = errorMessage;
            job.ErrorCode = errorCode;
            job.Status = "failed";
        }

        public AiProductMatchJobState Get(string jobId)
            => !string.IsNullOrWhiteSpace(jobId) && _jobs.TryGetValue(jobId, out var job) ? job : null;

        private void Prune()
        {
            var cutoff = DateTime.UtcNow - JobTtl;
            foreach (var pair in _jobs)
                if (pair.Value.CreatedAtUtc < cutoff)
                    _jobs.TryRemove(pair.Key, out _);
        }
    }
}
