using System.Text.Json.Serialization;
using FundPortfolio.Api;
using FundPortfolio.Api.Features.DeletePortfolio;
using FundPortfolio.Api.Features.ListFunds;
using FundPortfolio.Api.Features.ListPortfolios;
using FundPortfolio.Api.Features.MigrateDatabase;
using FundPortfolio.Api.Features.ReadPortfolio;
using FundPortfolio.Api.Features.SavePortfolio;
using FundPortfolio.Api.Shared.Database;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDatabase().AddMigrateDatabase().AddAccessControl().AddApiDescription().AddProblemAnswers().AddValidation();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    // What the API does not know is refused: ignored, it would be lost without anyone noticing.
    options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    options.SerializerOptions.RespectNullableAnnotations = true;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});
builder.AddTelemetry();

await using var app = builder.Build();
if (args is ["migrate"])
{
    return app.Services.GetRequiredService<DatabaseMigration>().Run() ? 0 : 1;
}

app.UseProblemAnswers();
var portfolios = app.MapGroup(string.Empty)
    .WithTags("Portfolios")
    .ProducesProblem(StatusCodes.Status401Unauthorized)
    .ProducesProblem(StatusCodes.Status403Forbidden);
portfolios.MapListFunds();
portfolios.MapListPortfolios();
portfolios.MapReadPortfolio();
portfolios.MapSavePortfolio();
portfolios.MapDeletePortfolio();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready").AllowAnonymous();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

await app.RunAsync();
return 0;
