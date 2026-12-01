namespace Application.Common.Security
{
    public static class TarantulaDirectLogin
    {
        public const string Area = "Tarantula";

        public static bool Matches(string area, string controller, string action) =>
            area == Area && controller == "Console" && action == "Login";
    }
}
