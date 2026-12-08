using Api.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.OpenApi.Models;

namespace Api.Swagger;

internal static class SwaggerConfiguration
{
    public static void AddApiSwagger(this IServiceCollection services)
    {
        services.AddSwaggerGen(c =>
        {
            c.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "MehradVico.Api.xml"), true);
            c.SwaggerDoc("v2", new OpenApiInfo
            {
                Title = "Pastil.Api",
                Version = "v2",
            });
            var security = new OpenApiSecurityScheme
            {
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Reference = new OpenApiReference
                {
                    Id = JwtBearerDefaults.AuthenticationScheme,
                    Type = ReferenceType.SecurityScheme
                }
            };
            c.AddSecurityDefinition(security.Reference.Id, security);
            c.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                { security, Array.Empty<string>() }
            });

            c.OperationFilter<AddRequiredHeaderParameter>();
            c.SchemaFilter<AddSwaggerSchemaFilter>();
            c.SchemaFilter<EnumSchemaFilter>();
            c.DocumentFilter<AlphabeticalTagsDocumentFilter>();
        });
    }

    public static void UseApiSwagger(this WebApplication app)
    {
        app.UseSwaggerAccessControl();
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v2/swagger.json", "Pastil API v2");
            options.DocExpansion(
                Swashbuckle.AspNetCore.SwaggerUI.DocExpansion.None
            );
            options.DefaultModelsExpandDepth(-1);
            options.DefaultModelExpandDepth(-1);
            options.EnableFilter();
            options.EnableDeepLinking();
        });
    }
}
