namespace Riva.Api.Contracts;

/// <summary>
/// The liveness body: one status word, <c>ok</c> while the process answers. It is a named type rather than an
/// anonymous object so the OpenAPI document can describe the shape it publishes.
/// </summary>
public sealed record HealthResponse(string Status);
