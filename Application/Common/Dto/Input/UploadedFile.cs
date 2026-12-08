using System;
using System.IO;

namespace Application.Common.Dto.Input;

public sealed record UploadedFile(string FileName, long Length, Func<Stream> OpenReadStream);
