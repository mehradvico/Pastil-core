using Application.Common.Dto.Input;
using Microsoft.AspNetCore.Http;

namespace Api.Http;

internal static class UploadedFileRequest
{
    public static UploadedFile? FromFormFile(IFormFile? file) =>
        file == null ? null : new UploadedFile(file.FileName, file.Length, file.OpenReadStream);
}
