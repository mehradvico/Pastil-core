using Application.Common.Dto.Result;
using Application.Common.Storage;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.Filing.PictureSrv.Iface;
using ImageMagick;
using ImageMagick.Formats;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using UploadGuards;


namespace File.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PictureUploadController : ControllerBase
    {
        private static readonly IReadOnlyDictionary<string, int> ThumbnailWidths = new Dictionary<string, int>
        {
            ["lg"] = 900,
            ["md"] = 500,
            ["sm"] = 300
        };

        private readonly IPictureService pictureService;
        private readonly IObjectStorageService objectStorageService;
        public PictureUploadController(IPictureService pictureService, IObjectStorageService objectStorageService)
        {
            this.pictureService = pictureService;
            this.objectStorageService = objectStorageService;
        }

        private async Task SaveAsync(string relativeDir, string fileName, Stream content, string contentType, CancellationToken cancellationToken)
        {
            if (objectStorageService.IsConfigured)
            {
                content.Position = 0;
                await objectStorageService.UploadAsync($"{relativeDir}/{fileName}", content, contentType, cancellationToken);
            }
            else
            {
                var diskDir = Path.Combine("wwwroot", relativeDir.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(diskDir);
                content.Position = 0;
                await using var fs = System.IO.File.Create(Path.Combine(diskDir, fileName));
                await content.CopyToAsync(fs, cancellationToken);
            }
        }

        [HttpPost]
        [EnableRateLimiting("PictureUpload")]
        [RequestSizeLimit(15 * 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = 15 * 1024 * 1024)]
        public async Task<IActionResult> Post(IFormFile PictureFile)
        {
            string[] allowVideoExtensions = { ".mp4", ".webm", ".ogg" };

            if (PictureFile == null || PictureFile.Length <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.Unsuccess));

            var now = DateTime.Now;
            var extension = Path.GetExtension(PictureFile.FileName)?.ToLowerInvariant() ?? string.Empty;
            var imageFormat = GetPictureFormat(extension);
            var isVideo = allowVideoExtensions.Contains(extension);
            if (!isVideo && imageFormat == MagickFormat.Unknown)
                return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

            await using var upload = PictureFile.OpenReadStream();
            if (!await UploadSignature.MatchesExtensionAsync(upload, extension, HttpContext.RequestAborted))
                return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

            var originalName = Path.GetFileName(PictureFile.FileName);
            var guid = Guid.NewGuid().ToString("N");
            var relativeDir = string.Join('/', "Media", now.Year.ToString(), now.Month.ToString(), now.Day.ToString());

            if (isVideo)
            {
                await SaveAsync(relativeDir, guid + extension, upload, PictureFile.ContentType, HttpContext.RequestAborted);

                var dtoVideo = new PictureDto
                {
                    Size = PictureFile.Length,
                    ContentType = PictureFile.ContentType,
                    CreateDate = now,
                    Extension = extension,
                    Name = guid + extension,
                    GuidName = guid,
                    Url = "/" + relativeDir,
                    OrginalName = originalName
                };

                var vr = await pictureService.InsertAsyncDto(dtoVideo);
                return Ok(vr);
            }

            using var images = new MagickImageCollection();
            using var mainBuffer = new MemoryStream();
            try
            {
                if (!ReadPictures(upload, imageFormat, images))
                    return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));

                EncodePictures(images, mainBuffer, MagickFormat.WebP);
            }
            catch (MagickException)
            {
                return Ok(new BaseResultDto(false, Resource.Notification.FileNotAllow));
            }

            var mainSize = mainBuffer.Length;
            await SaveAsync(relativeDir, guid + ".webp", mainBuffer, "image/webp", HttpContext.RequestAborted);
            foreach (var (size, width) in ThumbnailWidths)
            {
                HttpContext.RequestAborted.ThrowIfCancellationRequested();
                using var thumbBuffer = new MemoryStream();
                EncodeThumbnail(images, thumbBuffer, MagickFormat.WebP, width);
                await SaveAsync(relativeDir, $"{guid}-{size}.webp", thumbBuffer, "image/webp", HttpContext.RequestAborted);
            }

            var dto = new PictureDto
            {
                Size = mainSize,
                ContentType = "image/webp",
                CreateDate = now,
                Extension = ".webp",
                Name = guid + ".webp",
                GuidName = guid,
                Url = "/" + relativeDir,
                OrginalName = originalName
            };

            var result = await pictureService.InsertAsyncDto(dto);
            return Ok(result);
        }


        private static MagickFormat GetPictureFormat(string extension) => extension?.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => MagickFormat.Jpeg,
            ".png" => MagickFormat.Png,
            ".webp" => MagickFormat.WebP,
            _ => MagickFormat.Unknown
        };

        private static bool ReadPictures(Stream stream, MagickFormat format, MagickImageCollection images)
        {
            const uint maxDimension = 8000;
            const long maxPixels = 25_000_000;
            const long maxAnimationPixels = 100_000_000;
            var settings = new MagickReadSettings { Format = format };

            images.Ping(stream, settings);
            if (images.Count == 0)
                return false;

            uint canvasWidth = 0;
            uint canvasHeight = 0;
            foreach (var frame in images)
            {
                canvasWidth = Math.Max(canvasWidth, Math.Max(frame.Width, frame.Page.Width));
                canvasHeight = Math.Max(canvasHeight, Math.Max(frame.Height, frame.Page.Height));
            }

            if (canvasWidth > maxDimension || canvasHeight > maxDimension)
                return false;

            var canvasPixels = (long)canvasWidth * canvasHeight;
            if (canvasPixels == 0 || canvasPixels > maxPixels || canvasPixels * images.Count > maxAnimationPixels)
                return false;

            stream.Position = 0;
            images.Read(stream, settings);
            if (images.Count > 1)
                images.Coalesce();

            return images.Count > 0;
        }

        private static void EncodePictures(MagickImageCollection images, Stream output, MagickFormat format)
        {
            foreach (var frame in images)
                frame.Quality = 85;

            if (format == MagickFormat.WebP)
                images.Write(output, new WebPWriteDefines { Lossless = images.Any(frame => frame.HasAlpha) });
            else
                images.Write(output, format);
        }

        private static void EncodeThumbnail(MagickImageCollection images, Stream output, MagickFormat format, int maxWidth)
        {
            using var thumbnail = new MagickImageCollection();
            foreach (var original in images)
            {
                var frame = original.Clone();
                thumbnail.Add(frame);
                if (frame.Width > maxWidth)
                {
                    var height = (uint)Math.Max(1, (long)maxWidth * frame.Height / frame.Width);
                    frame.Resize(new MagickGeometry((uint)maxWidth, height) { IgnoreAspectRatio = true });
                    frame.ResetPage();
                }
            }

            EncodePictures(thumbnail, output, format);
        }

        [HttpPut]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> Put()
        {
            try
            {
                foreach (var pic in pictureService.GetAll())
                {
                    var format = GetPictureFormat(pic.Extension);
                    if (format == MagickFormat.Unknown)
                        continue;

                    var directory = Path.Combine("wwwroot", pic.Url.TrimStart('/', '\\').Replace('/', Path.DirectorySeparatorChar));
                    var path = Path.Combine(directory, pic.Name);
                    if (!System.IO.File.Exists(path))
                        continue;

                    await using var source = System.IO.File.OpenRead(path);
                    if (!await UploadSignature.MatchesExtensionAsync(source, pic.Extension, HttpContext.RequestAborted))
                        continue;

                    using var images = new MagickImageCollection();
                    if (!ReadPictures(source, format, images))
                        continue;

                    foreach (var (size, width) in ThumbnailWidths)
                    {
                        var thumbnailName = $"{Path.GetFileNameWithoutExtension(pic.Name)}-{size}{pic.Extension}";
                        using var output = new MemoryStream();
                        EncodeThumbnail(images, output, format, width);
                        await using var destination = System.IO.File.Create(Path.Combine(directory, thumbnailName));
                        output.Position = 0;
                        await output.CopyToAsync(destination, HttpContext.RequestAborted);
                    }
                }

                return Ok();
            }
            catch
            {
                return Ok(new BaseResultDto(isSuccess: false, val: Resource.Notification.Unsuccess));
            }
        }
    }
}
