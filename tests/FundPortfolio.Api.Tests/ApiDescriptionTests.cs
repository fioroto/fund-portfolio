using System.Text.Json.Nodes;
using FundPortfolio.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace FundPortfolio.Api.Tests;

/// <summary>docs/openapi.json is what the program in Python is checked against, so it has to say what this API really takes.</summary>
public sealed class ApiDescriptionTests
{
    [Fact]
    public async Task The_document_in_the_repository_is_of_this_version()
    {
        await using var api = ApiSystem.StartWithoutDatabase();
        var documents = api.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");

        var document = await documents.GetOpenApiDocumentAsync(TestContext.Current.CancellationToken);
        var current = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, TestContext.Current.CancellationToken);

        var newFile = Path.Combine(AppContext.BaseDirectory, "openapi.new.json");
        await File.WriteAllTextAsync(newFile, current.ReplaceLineEndings("\n") + "\n", TestContext.Current.CancellationToken);
        var stored = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "openapi.json"), TestContext.Current.CancellationToken);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(current), JsonNode.Parse(stored)), $"The API changed. Copy {newFile} to docs/openapi.json.");
    }
}
