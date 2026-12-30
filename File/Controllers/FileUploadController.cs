using Application.Common.Dto.Result;
using Application.Services.Filing.FileSrv.Dto;
using Application.Services.Filing.FileSrv.Iface;
using File.Middleware;
using File.Uploads;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using UploadGuards;

namespace File.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class FileUploadController(IFileService fileService, UploadStorage storage, PictureProcessor processor)
        : ControllerBase
    {
        private const int MaxBytes = 80 * 1024 * 1024;

        [HttpPost]
        [EnableRateLimiting("FileUpload")]
        [RequestTimeout(10 * 60 * 1000)]
        [RequestSizeLimit(MaxBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxBytes, ValueCountLimit = 1, MemoryBufferThreshold = 1024 * 1024)]
        public async Task<IActionResult> Post(IFormFile file)
        {
            var timing = HttpContext.Features.Get<UploadTiming>();
            if (timing != null) timing.Received = timing.ElapsedMs;
            if (file == null || file.Length <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.Unsuccess));

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var contentType = UploadStorage.ContentTypeFor(extension);
            if (contentType == null || extension == ".ogg" || !MatchesMediaType(file.ContentType, contentType))
                return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

            var ct = HttpContext.RequestAborted;
            await using var upload = file.OpenReadStream();
            if (!await UploadSignature.MatchesExtensionAsync(upload, extension, ct)
                || (extension == ".gif" && !await processor.ValidateGifAsync(upload, ct)))
                return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

            var now = DateTime.Now;
            var fileName = Guid.NewGuid().ToString("N") + extension;
            var directory = $"StaticFile/{now.Year}/{now.Month}/{now.Day}";
            if (timing != null) timing.Processed = timing.ElapsedMs;
            await storage.SaveAsync($"{directory}/{fileName}", upload, contentType, ct);
            if (timing != null) timing.Stored = timing.ElapsedMs;

            ct.ThrowIfCancellationRequested();
            var result = await fileService.InsertAsyncDto(new FileDto
            {
                Size = file.Length,
                ContentType = contentType,
                CreateDate = now,
                Extension = extension,
                Name = fileName,
                Url = "/" + directory
            });
            if (result.IsSuccess) storage.Commit();
            return Ok(result);
        }

        private static bool MatchesMediaType(string declared, string expected)
        {
            var type = declared?.Split(';', 2)[0].Trim().ToLowerInvariant();
            return type == expected
                || (expected == "image/jpeg" && type == "image/jpg")
                || (expected == "video/quicktime" && type is "video/mov" or "video/mp4");
        }
    }
}
