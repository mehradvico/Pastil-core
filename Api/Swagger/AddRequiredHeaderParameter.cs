using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Api.Swagger;

public class AddRequiredHeaderParameter : IOperationFilter
{

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {

        if (operation.Parameters == null)
            operation.Parameters = new List<OpenApiParameter>();

        operation.Parameters.Add(new OpenApiParameter()
        {
            Name = "Accept-Language",
            Description = "Language Culture fa,en-US,...",
            In = ParameterLocation.Header,
            Schema = new OpenApiSchema() { Type = "String" },
            Required = false,
        });
        operation.Parameters.Add(new OpenApiParameter()
        {
            Name = "StoreId",
            Description = "Your StoreId",
            In = ParameterLocation.Header,
            Schema = new OpenApiSchema() { Type = "Long" },
            Required = false,
        });

    }
}
