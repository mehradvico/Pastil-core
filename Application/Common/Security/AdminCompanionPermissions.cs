namespace Application.Common.Security;

public static class AdminCompanionPermissions
{
    public const string DashboardPath = "/hangfire";
    public const string NoticePath = "/hubs/notices";
    public const string DashboardController = "Hangfire";
    public const string NoticeController = "NoticeHub";
    public const string PictureController = "PictureUpload";

    public static readonly (string Controller, string Action, string HttpMethod, string Name)[] All =
    {
        (DashboardController, "Access", "GET", "داشبورد وظایف پس‌زمینه"),
        (NoticeController, "Connect", "GET", "اتصال به اعلان‌های مدیریت"),
        (PictureController, "Put", "PUT", "بازسازی تصاویر")
    };
}
