using Application.Common.Dto.Result;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.Filing.PictureSrv.Iface;
using File.Middleware;
using File.Uploads;
using ImageMagick;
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
    public class PictureUploadController(IPictureService pictureService, UploadStorage storage, PictureProcessor processor)
        : ControllerBase
    {
        private const int MaxBytes = 15 * 1024 * 1024;

        [HttpPost]
        [EnableRateLimiting("PictureUpload")]
        [RequestTimeout(3 * 60 * 1000)]
        [RequestSizeLimit(MaxBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxBytes, ValueCountLimit = 1, MemoryBufferThreshold = 1024 * 1024)]
        public async Task<IActionResult> Post(IFormFile PictureFile)
        {
            var timing = HttpContext.Features.Get<UploadTiming>();
            if (timing != null) timing.Received = timing.ElapsedMs;
            if (PictureFile == null || PictureFile.Length <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.Unsuccess));

            var ct = HttpContext.RequestAborted;
            var extension = Path.GetExtension(PictureFile.FileName).ToLowerInvariant();
            var format = PictureProcessor.FormatFor(extension);
            var isVideo = extension is ".mp4" or ".webm" or ".ogg";
            var contentType = UploadStorage.ContentTypeFor(extension);
            if (contentType == null || (!isVideo && format == MagickFormat.Unknown))
                return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

            await using var upload = PictureFile.OpenReadStream();
            if (!await UploadSignature.MatchesExtensionAsync(upload, extension, ct))
                return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

            var now = DateTime.Now;
            var guid = Guid.NewGuid().ToString("N");
            var directory = $"Media/{now.Year}/{now.Month}/{now.Day}";
            var size = PictureFile.Length;
            if (isVideo || format == MagickFormat.Gif)
            {
                if (format == MagickFormat.Gif && !await processor.ValidateGifAsync(upload, ct))
                    return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

                if (timing != null) timing.Processed = timing.ElapsedMs;
                await storage.SaveAsync($"{directory}/{guid}{extension}", upload, contentType, ct);
            }
            else
            {
                var variants = await processor.EncodeAsync(upload, format, rebuild: false, ct);
                if (variants == null)
                    return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

                extension = ".webp";
                contentType = "image/webp";
                size = variants[0].Bytes.Count;
                if (timing != null) timing.Processed = timing.ElapsedMs;
                await storage.SaveWebpAsync($"{directory}/{guid}", variants, ct);
            }

            if (timing != null) timing.Stored = timing.ElapsedMs;
            ct.ThrowIfCancellationRequested();
            var result = await pictureService.InsertAsyncDto(new PictureDto
            {
                Size = size,
                ContentType = contentType,
                CreateDate = now,
                Extension = extension,
                Name = guid + extension,
                GuidName = guid,
                Url = "/" + directory,
                OrginalName = Path.GetFileName(PictureFile.FileName)
            });
            if (result.IsSuccess) storage.Commit();
            return Ok(result);
        }

        [HttpPut]
        [Authorize(Policy = "AdminOnly")]
        [EnableRateLimiting("RebuildPictures")]
        public async Task<IActionResult> Put()
        {
            var ct = HttpContext.RequestAborted;
            try
            {
                foreach (var pic in pictureService.GetAll())
                {
                    ct.ThrowIfCancellationRequested();
                    var format = PictureProcessor.FormatFor(pic.Extension);
                    if (format is MagickFormat.Unknown or MagickFormat.Gif)
                        continue;

                    var directory = Path.Combine("wwwroot", pic.Url.TrimStart('/', '\\').Replace('/', Path.DirectorySeparatorChar));
                    var path = Path.Combine(directory, pic.Name);
                    if (!System.IO.File.Exists(path))
                        continue;

                    await using var source = System.IO.File.OpenRead(path);
                    if (!await UploadSignature.MatchesExtensionAsync(source, pic.Extension, ct))
                        continue;

                    var variants = await processor.EncodeAsync(source, format, rebuild: true, ct);
                    if (variants == null) continue;
                    foreach (var variant in variants)
                    {
                        var name = $"{Path.GetFileNameWithoutExtension(pic.Name)}{variant.Suffix}{pic.Extension}";
                        await using var destination = System.IO.File.Create(Path.Combine(directory, name));
                        await destination.WriteAsync(variant.Bytes.AsMemory(), ct);
                    }
                }

                return Ok();
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                return Ok(new BaseResultDto(isSuccess: false, val: Resource.Notification.Unsuccess));
            }
        }
    }
}
