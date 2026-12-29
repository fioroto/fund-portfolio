using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace FundPortfolio.Api.Tests.Infrastructure;

/// <summary>What the program in Python sends: numbers as text, and nothing where there is nothing to say.</summary>
internal static class Bodies
{
    public const string Bova11 = "10406511000161";
    public const string October = "2026-10-31";
    public const string November = "2026-11-30";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    public static string DaysFromNow(int days) => Today.AddDays(days).ToString("O", null);

    public static JsonObject Released(string assetName = "Banco do Brasil", int holdings = 3)
    {
        var body = Parse("""
            {
              "fundName": "ISHARES IBOVESPA CLASSE DE ÍNDICE",
              "isReleased": true,
              "netAssetValue": "8283122873.2",
              "hiddenPercentage": "0",
              "undetailedPercentage": "0.012346",
              "presentation": "Holdings",
              "sourceFile": "cda_fi_202611.zip",
              "scriptVersion": "1.0.0",
              "contentHash": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
            }
            """);
        body["displayUntil"] = DaysFromNow(30);
        body["holdings"] = new JsonArray([.. Enumerable.Range(1, holdings).Select(order => Holding(assetName, order))]);
        return body;
    }

    public static JsonObject Blocked(string reason = "Hidden", string? hiddenUntil = null)
    {
        var body = Parse("""
            {
              "fundName": "ISHARES IBOVESPA CLASSE DE ÍNDICE",
              "isReleased": false,
              "sourceFile": "cda_fi_202611.zip",
              "scriptVersion": "1.0.0",
              "contentHash": "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210"
            }
            """);
        body["blockReason"] = reason;
        body["hiddenUntil"] = hiddenUntil;
        return body;
    }

    public static HttpContent ToContent(JsonNode? body)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(body?.ToJsonString() ?? "null"));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    public static JsonObject Parse(string json) => JsonNode.Parse(json)!.AsObject();

    private static JsonObject Holding(string assetName, int order)
    {
        var holding = Parse("""
            {
              "holdingKind": "Asset",
              "assetType": "Stock",
              "assetCode": "BBAS3",
              "isin": "BRBBASACNOR3",
              "assetDescription": "BBAS3, ação ordinária",
              "issuer": "Banco do Brasil",
              "sector": "Bancos",
              "maturityDate": "2033-08-11",
              "country": "Brasil",
              "heldFundCnpj": "0A1B2C3D4E5F06",
              "quantity": "12345678.12345678",
              "marketValue": "-1500000000.01",
              "weight": "-18.109112"
            }
            """);
        holding["assetName"] = $"{assetName} {order}";
        return holding;
    }
}
