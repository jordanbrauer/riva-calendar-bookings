using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Riva.Api.Contracts;
using Xunit;

namespace Riva.Api.Tests;

/// <summary>
/// Proves the published contract instead of the code that writes it: the document is fetched over HTTP from
/// the same pipeline a reviewer's browser talks to, and every assertion is made on the JSON that comes back.
/// The document has to be generated from the controllers, so the checks are written against what the
/// controllers and their declared attributes produce — the paths they route, the parameters they bind, the
/// DTOs they return and the problem schemas they declare — rather than against a checked-in copy that could
/// drift. The Scalar page is checked for the same reason: the reference must be the self-hosted bundle, not
/// a redirect to a CDN.
/// </summary>
public sealed class OpenApiDocumentTests : IClassFixture<RivaApiFixture>
{
    private static readonly string[] ExpectedPaths =
    [
        "/api/bookings",
        "/api/bookings/{id}",
        "/api/health",
        "/api/rooms",
    ];

    private readonly HttpClient _client;

    public OpenApiDocumentTests(RivaApiFixture database)
    {
        _client = database.CreateClient();
    }

    [Fact]
    public async Task Get_openapi_document_answers_the_document_generated_from_the_controllers()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = await ReadDocumentAsync(response);
        var root = document.RootElement;

        Assert.StartsWith("3.", root.GetProperty("openapi").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("info").GetProperty("title").GetString()));

        // Exactly the routes the controllers declare, and nothing a hand-written file could invent.
        var paths = root
            .GetProperty("paths")
            .EnumerateObject()
            .Select(path => path.Name)
            .Order(StringComparer.Ordinal);
        Assert.Equal(ExpectedPaths, paths);

        Assert.Equal(
            new[] { "delete" },
            OperationNames(root, "/api/bookings/{id}"));
        Assert.Equal(new[] { "get", "post" }, OperationNames(root, "/api/bookings"));

        // The schemas are the DTOs themselves: a schema whose property names did not match the contract
        // record would mean the document was written by hand or has fallen behind the code.
        var schemas = root.GetProperty("components").GetProperty("schemas");
        Assert.Equal(
            new[] { "bookerName", "endAt", "id", "roomId", "roomName", "startAt" },
            SchemaPropertyNames(schemas.GetProperty(nameof(BookingResponse))));

        Assert.True(schemas.TryGetProperty(nameof(CreateBookingRequest), out _));
        Assert.True(schemas.TryGetProperty(nameof(RoomResponse), out _));
        Assert.True(schemas.TryGetProperty(nameof(HealthResponse), out _));
    }

    [Fact]
    public async Task Get_openapi_document_declares_the_query_and_path_parameters()
    {
        using var document = await GetDocumentAsync();
        var root = document.RootElement;

        var date = FindParameter(Operation(root, "/api/bookings", "get"), "date", "query");
        Assert.Equal("string", date.GetProperty("schema").GetProperty("type").GetString());
        Assert.Contains("yyyy-MM-dd", date.GetProperty("description").GetString());

        // The pattern comes from the action's int parameter, so it is the generator's work and not prose.
        var id = FindParameter(Operation(root, "/api/bookings/{id}", "delete"), "id", "path");
        Assert.True(id.GetProperty("required").GetBoolean());
        Assert.Equal("integer", id.GetProperty("schema").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Get_openapi_document_declares_the_request_body_and_every_success_schema()
    {
        using var document = await GetDocumentAsync();
        var root = document.RootElement;

        var create = Operation(root, "/api/bookings", "post");
        var requestBody = create.GetProperty("requestBody");
        Assert.True(requestBody.GetProperty("required").GetBoolean());

        var bodySchema = requestBody
            .GetProperty("content")
            .GetProperty("application/json")
            .GetProperty("schema");
        Assert.Equal(ExpectedReference(nameof(CreateBookingRequest)), SchemaReference(bodySchema));

        // 201 carries the stored booking, not a bare status.
        Assert.Equal(
            ExpectedReference(nameof(BookingResponse)),
            SchemaReference(JsonSchemaReference(SuccessResponse(create, "201"))));

        Assert.Equal(
            ExpectedReference(nameof(BookingResponse)),
            ArrayItemSchemaReference(SuccessResponse(Operation(root, "/api/bookings", "get"), "200")));
        Assert.Equal(
            ExpectedReference(nameof(RoomResponse)),
            ArrayItemSchemaReference(SuccessResponse(Operation(root, "/api/rooms", "get"), "200")));
        Assert.Equal(
            ExpectedReference(nameof(HealthResponse)),
            SchemaReference(JsonSchemaReference(SuccessResponse(Operation(root, "/api/health", "get"), "200"))));

        // 204 has no body, so it must declare no content rather than an empty schema.
        var cancel = Operation(root, "/api/bookings/{id}", "delete").GetProperty("responses");
        Assert.False(cancel.GetProperty("204").TryGetProperty("content", out _));
    }

    [Fact]
    public async Task Get_openapi_document_declares_the_validation_and_problem_schemas()
    {
        using var document = await GetDocumentAsync();
        var root = document.RootElement;

        var dayListing = Operation(root, "/api/bookings", "get").GetProperty("responses");
        var create = Operation(root, "/api/bookings", "post").GetProperty("responses");
        var cancel = Operation(root, "/api/bookings/{id}", "delete").GetProperty("responses");

        // The automatic [ApiController] 400 is invisible without the declaration, so this is the assertion
        // that keeps it declared.
        AssertProblem(dayListing, "400", nameof(Microsoft.AspNetCore.Mvc.ValidationProblemDetails));
        AssertProblem(create, "400", nameof(Microsoft.AspNetCore.Mvc.ValidationProblemDetails));

        AssertProblem(create, "404", nameof(Microsoft.AspNetCore.Mvc.ProblemDetails));
        AssertProblem(create, "409", nameof(Microsoft.AspNetCore.Mvc.ProblemDetails));
        AssertProblem(create, "503", nameof(Microsoft.AspNetCore.Mvc.ProblemDetails));

        AssertProblem(cancel, "404", nameof(Microsoft.AspNetCore.Mvc.ProblemDetails));
        AssertProblem(cancel, "409", nameof(Microsoft.AspNetCore.Mvc.ProblemDetails));
        AssertProblem(cancel, "503", nameof(Microsoft.AspNetCore.Mvc.ProblemDetails));

        // The 204 success must not be asked to answer a problem body.
        Assert.False(cancel.GetProperty("204").TryGetProperty("content", out _));
    }

    [Fact]
    public async Task Get_scalar_reference_serves_the_self_hosted_bundle_without_a_cdn()
    {
        var response = await _client.GetAsync("/scalar/v1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);

        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("Scalar API Reference", html);
        Assert.Contains("openapi/v1.json", html);

        // Every asset the page loads is same-origin: an absolute or protocol-relative URL would mean the
        // reference depends on a CDN, which the ticket rules out.
        var assetUrls = AssetUrls(html);
        Assert.NotEmpty(assetUrls);
        Assert.All(assetUrls, url => Assert.False(
            url.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("//", StringComparison.Ordinal),
            $"The Scalar page loads '{url}', which is not served by this application."));

        // The bundle the page names is served by the application itself, so "self-hosted" has evidence
        // beyond the absence of a CDN link.
        var script = await _client.GetAsync("/scalar/scalar.js");
        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
        Assert.True(script.Content.Headers.ContentLength > 0);
    }

    private static IEnumerable<string> AssetUrls(string html)
    {
        return Regex
            .Matches(html, "(?:src|href)=\"([^\"]*)\"")
            .Select(match => match.Groups[1].Value);
    }

    private static JsonElement Operation(JsonElement root, string path, string method)
    {
        return root.GetProperty("paths").GetProperty(path).GetProperty(method);
    }

    private static IReadOnlyList<string> OperationNames(JsonElement root, string path)
    {
        return root
            .GetProperty("paths")
            .GetProperty(path)
            .EnumerateObject()
            .Select(operation => operation.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static IReadOnlyList<string> SchemaPropertyNames(JsonElement schema)
    {
        return schema
            .GetProperty("properties")
            .EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static JsonElement FindParameter(JsonElement operation, string name, string location)
    {
        return operation
            .GetProperty("parameters")
            .EnumerateArray()
            .Single(parameter =>
                parameter.GetProperty("name").GetString() == name
                && parameter.GetProperty("in").GetString() == location);
    }

    private static JsonElement SuccessResponse(JsonElement operation, string statusCode)
    {
        return operation.GetProperty("responses").GetProperty(statusCode);
    }

    private static JsonElement JsonSchemaReference(JsonElement response)
    {
        return response.GetProperty("content").GetProperty("application/json").GetProperty("schema");
    }

    private static string ExpectedReference(string schemaName)
    {
        return $"#/components/schemas/{schemaName}";
    }

    private static string SchemaReference(JsonElement schema)
    {
        return schema.GetProperty("$ref").GetString()!;
    }

    private static string ArrayItemSchemaReference(JsonElement response)
    {
        var schema = JsonSchemaReference(response);

        Assert.Equal("array", schema.GetProperty("type").GetString());

        return SchemaReference(schema.GetProperty("items"));
    }

    private static void AssertProblem(JsonElement responses, string statusCode, string schemaName)
    {
        var response = responses.GetProperty(statusCode);

        // The endpoints answer RFC 7807 bodies, so the document must name that media type and must not
        // pretend the same status is written as plain text or generic JSON.
        Assert.Equal(
            new[] { "application/problem+json" },
            response.GetProperty("content").EnumerateObject().Select(content => content.Name));

        Assert.Equal(
            ExpectedReference(schemaName),
            SchemaReference(
                response.GetProperty("content").GetProperty("application/problem+json").GetProperty("schema")));
    }

    private async Task<JsonDocument> GetDocumentAsync()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await ReadDocumentAsync(response);
    }

    private static async Task<JsonDocument> ReadDocumentAsync(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }
}
