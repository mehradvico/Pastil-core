using Api.Authorization;
using Api.BackgroundJobs;
using Api.Services.Hesabfa;
using Application.Common.Dto.Result;
using Application.Services.FinanceSrvs.HesabfaSrv;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers;

[Area("Admin")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize(Policy = PolicyNames.SuperAdminOnly)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HesabfaController : ControllerBase
{
    private readonly HesabfaSyncService _service;
    private readonly HesabfaClient _client;
    private readonly HesabfaLedgerReader _reader;
    private readonly HesabfaOptions _options;
    private readonly IBackgroundJobClient _jobs;

    public HesabfaController(HesabfaSyncService service, HesabfaClient client, HesabfaLedgerReader reader,
        HesabfaOptions options, IBackgroundJobClient jobs)
    {
        _service = service; _client = client; _reader = reader; _options = options; _jobs = jobs;
    }

    /// <summary>وضعیت عملیاتی اتصال، بدون افشای کلید یا توکن.</summary>
    [HttpGet]
    public IActionResult Get() => Ok(new BaseResultDto<object>(true, _service.Status()));

    [HttpGet("NativeIncome/Preview")]
    public async Task<IActionResult> NativeIncomePreview(CancellationToken ct)
    {
        try { return Ok(new BaseResultDto<object>(true, await _service.PreviewNativeIncomeAsync(ct))); }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    [HttpPost("NativeIncome/Sync")]
    public IActionResult NativeIncomeSync()
    {
        try
        {
            _options.ValidateNativeIncome();
            if (!_options.NativeIncomeAutoSync) throw new HesabfaException("ثبت خودکار رسید درآمد در تنظیمات فعال نشده است.");
            var jobId = _jobs.Enqueue<HesabfaSyncJob>(job => job.RunAsync(CancellationToken.None));
            return Ok(new BaseResultDto<HesabfaSyncResultDto>(true, new HesabfaSyncResultDto
                { JobId = jobId, Message = "تطبیق رسیدهای درآمد و اسناد مالی در صف قرار گرفت؛ نتیجه از وضعیت اتصال قابل پیگیری است." }));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>تعداد و نمونهٔ همهٔ ارائه‌دهندگان حذف‌نشده؛ بدون تغییر در حسابفا.</summary>
    [HttpGet("Providers/Preview")]
    public async Task<IActionResult> ProvidersPreview(CancellationToken ct)
    {
        try { return Ok(new BaseResultDto<HesabfaProviderPreviewDto>(true, await _service.PreviewProvidersAsync(ct))); }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>انتقال یکجای ارائه‌دهندگان به اشخاص حسابفا؛ مستقل از ثبت اسناد مالی.</summary>
    [HttpPost("Providers/Sync")]
    public IActionResult SyncProviders()
    {
        try
        {
            var runId = _service.QueueProviderSync();
            var jobId = _jobs.Enqueue<HesabfaSyncJob>(job => job.RunProvidersAsync(runId, CancellationToken.None));
            _service.LinkProviderJob(runId, jobId);
            return Ok(new BaseResultDto<HesabfaSyncResultDto>(true, new HesabfaSyncResultDto
            {
                JobId = jobId, RunId = runId, Message = "انتقال ارائه‌دهندگان در صف قرار گرفت؛ پیشرفت در وضعیت اتصال نمایش داده می‌شود."
            }));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>وضعیت همان اجرای انتقال، شامل خطای اتصال پیش از شروع انتقال.</summary>
    [HttpGet("Providers/Status/{runId}")]
    public IActionResult ProviderStatus(string runId)
    {
        try
        {
            var progress = _service.ProviderRunStatus(runId);
            return Ok(new BaseResultDto<HesabfaProviderSyncProgressDto>(progress != null, progress!));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>دریافت فقط‌خواندنی سال مالی، واحد پول و اعتبار نگاشت حساب‌ها.</summary>
    [HttpGet("Connection")]
    public async Task<IActionResult> Connection(CancellationToken ct)
    {
        try { return Ok(new BaseResultDto<HesabfaConnectionDto>(true, await _client.ReadConnectionAsync(ct))); }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    [HttpGet("Catalog/Preview")]
    public async Task<IActionResult> CatalogPreview(CancellationToken ct)
    {
        try { return Ok(new BaseResultDto<object>(true, await _service.PreviewCatalogAsync(ct))); }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    [HttpPost("Catalog/Sync")]
    public IActionResult SyncCatalog()
    {
        try
        {
            var runId = _service.QueueCatalogSync();
            var jobId = _jobs.Enqueue<HesabfaSyncJob>(job => job.RunCatalogAsync(runId, CancellationToken.None));
            _service.LinkCatalogJob(runId, jobId);
            return Ok(new BaseResultDto<HesabfaSyncResultDto>(true, new HesabfaSyncResultDto
            { JobId = jobId, RunId = runId, Message = "انتقال کالا و خدمات فعال در صف قرار گرفت؛ موجودی یا سند مالی تغییر نمی‌کند." }));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    [HttpGet("Catalog/Status/{runId}")]
    public IActionResult CatalogStatus(string runId)
    {
        try
        {
            var progress = _service.CatalogRunStatus(runId);
            return Ok(new BaseResultDto<HesabfaCatalogProgress>(progress != null, progress!));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>پیش‌نمایش سند یک روز به تومان؛ در حسابفا چیزی نمی‌نویسد.</summary>
    [HttpGet("Preview")]
    public async Task<IActionResult> Preview([FromQuery] DateTime date, CancellationToken ct)
    {
        try
        {
            var remote = await _client.ReadConnectionAsync(ct);
            if (date.Date < remote.StartDate || date.Date > remote.EndDate || date.Date > HesabfaSyncService.TehranToday())
                throw new HesabfaException("تاریخ باید داخل سال مالی مقصد و حداکثر تا امروز باشد.");
            return Ok(new BaseResultDto<HesabfaDayPreviewDto>(true, await _service.PreviewAccountingAsync(date, remote, ct)));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>مانده‌های قابل استخراج از تاریخچهٔ پاستیل، پیش از شروع سال مالی.</summary>
    [HttpGet("OpeningPreview")]
    public async Task<IActionResult> OpeningPreview(CancellationToken ct)
    {
        try
        {
            if (!_options.IncludeOpeningBalances) throw new HesabfaException("محاسبهٔ افتتاحیه در تنظیمات اتصال فعال نیست.");
            var remote = await _client.ReadConnectionAsync(ct);
            return Ok(new BaseResultDto<HesabfaDayPreviewDto>(true, await _service.PreviewAccountingAsync(remote.StartDate, remote, ct, opening: true)));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>بررسی پوشش تمام سوابق با سال‌های مالی متناظر، بدون ثبت سند.</summary>
    [HttpGet("History/Preview")]
    public async Task<IActionResult> HistoryPreview(CancellationToken ct)
    {
        try { return Ok(new BaseResultDto<HesabfaHistoryPreviewDto>(true, await _service.PreviewHistoryAsync(ct))); }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>صف انتقال تمام سوابق به سال مالی متناظر هر روز.</summary>
    [HttpPost("History/Sync")]
    public async Task<IActionResult> SyncHistory(CancellationToken ct)
    {
        try
        {
            var preview = await _service.PreviewHistoryAsync(ct);
            var runId = _service.QueueHistorySync(preview);
            var jobId = _jobs.Enqueue<HesabfaSyncJob>(job => job.RunHistoryAsync(runId, CancellationToken.None));
            _service.LinkHistoryJob(runId, jobId);
            return Ok(new BaseResultDto<HesabfaSyncResultDto>(true, new HesabfaSyncResultDto
            {
                JobId = jobId, RunId = runId,
                Message = "انتقال تمام سوابق با حفظ سال مالی هر درآمد در صف قرار گرفت؛ نتیجه از وضعیت همین اجرا قابل پیگیری است."
            }));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    [HttpGet("History/Status/{runId}")]
    public IActionResult HistoryStatus(string runId)
    {
        try
        {
            var progress = _service.HistoryRunStatus(runId);
            return Ok(new BaseResultDto<HesabfaHistoryProgressDto>(progress != null, progress!));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    /// <summary>صف همگام‌سازی/ارسال مجدد حداکثر ۳۱ روز؛ شناسهٔ job برای پیگیری برمی‌گردد.</summary>
    [HttpPost("Sync")]
    public async Task<IActionResult> Sync([FromBody] HesabfaSyncRequest? request, CancellationToken ct)
    {
        try
        {
            if (request == null) throw new HesabfaException("بازهٔ همگام‌سازی الزامی است.");
            HesabfaSyncService.ValidateRange(request.FromDate, request.ToDate);
            var remote = await _client.ReadConnectionAsync(ct);
            if (remote.Closed || request.FromDate.Date < remote.StartDate || request.ToDate.Date > remote.EndDate
                || request.ToDate.Date > HesabfaSyncService.TehranToday())
                throw new HesabfaException("بازه باید داخل سال مالی باز حسابفا و حداکثر تا امروز باشد.");
            var jobId = _jobs.Enqueue<HesabfaSyncJob>(job => job.RunRangeAsync(request.FromDate.Date, request.ToDate.Date, CancellationToken.None));
            return Ok(new BaseResultDto<HesabfaSyncResultDto>(true, new()
            {
                JobId = jobId, Message = "همگام‌سازی در صف قرار گرفت؛ نتیجه از وضعیت اتصال قابل پیگیری است."
            }));
        }
        catch (HesabfaException ex) { return Failure(ex); }
    }

    private IActionResult Failure(HesabfaException ex) => Ok(new BaseResultDto(false, ex.Message, ex.ErrorCode));
}
