namespace Fonoteca.WebApi.OpenApi;

/// <param name="Path">With the parameters as <c>{name}</c> and no constraint.</param>
/// <param name="RequestBody">Null where the route takes none.</param>
/// <param name="Response">Null where the route declares no body, or answers none.</param>
/// <param name="NeedsSession">False for the routes a visitor may call.</param>
internal sealed record ApiOperation(
    string Method,
    string Path,
    IReadOnlyList<ApiParameter> Parameters,
    Type? RequestBody,
    Type? Response,
    bool NeedsSession);

/// <param name="Location">"path" or "query".</param>
internal sealed record ApiParameter(string Name, string Location, Type Type, bool IsRequired);
