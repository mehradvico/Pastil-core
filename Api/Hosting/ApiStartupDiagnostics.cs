namespace Api.Hosting;

internal static class ApiStartupDiagnostics
{
    public static void LogStartupWarnings(this WebApplication app)
    {
        if (Application.Common.Security.JwtKeyPolicy.IsWeak(app.Configuration["JWtConfig:key"]))
            app.Logger.LogWarning("JWtConfig:key is shorter than {Bytes} bytes; use a random key of at least 32 bytes (a short HS256 key can be brute-forced offline from any issued token).", Application.Common.Security.JwtKeyPolicy.RecommendedMinimumBytes);

        if (!app.Environment.IsDevelopment())
        {
            if (app.Configuration.GetValue<bool>("PaymentTestMode:Enabled"))
            {
                if (app.Environment.IsProduction() && !app.Configuration.GetValue<bool>("PaymentTestMode:AllowInProduction"))
                    app.Logger.LogWarning("PaymentTestMode:Enabled is TRUE but ignored in Production (set PaymentTestMode:AllowInProduction=true to really simulate payments).");
                else
                    app.Logger.LogWarning("PaymentTestMode:Enabled is TRUE outside Development — payments are simulated, no real gateway is charged.");
            }
            if (app.Configuration.GetValue<bool>("Shipping:TestMode"))
                app.Logger.LogWarning("Shipping:TestMode is TRUE outside Development — shipment quotes/orders are simulated, no real courier is booked.");
        }
    }
}
