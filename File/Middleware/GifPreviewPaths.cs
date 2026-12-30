using System.Text.RegularExpressions;

namespace File.Middleware;

internal static partial class GifPreviewPaths
{
    [GeneratedRegex(@"\A(/Media/[0-9]{4}/[0-9]{1,2}/[0-9]{1,2}/[a-f0-9]{32})-(?:sm|md|lg)\.gif\z")]
    private static partial Regex PreviewPath();

    public static void UseGifPreviewPaths(this IApplicationBuilder app)
    {
        // Existing clients add size suffixes. Serve the original animation from disk or S3.
        app.Use((context, next) =>
        {
            var request = context.Request;
            if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
                && request.Path.Value is { } path && path.EndsWith(".gif", StringComparison.Ordinal)
                && PreviewPath().Match(path) is { Success: true } match)
                request.Path = match.Groups[1].Value + ".gif";

            return next(context);
        });
    }
}
