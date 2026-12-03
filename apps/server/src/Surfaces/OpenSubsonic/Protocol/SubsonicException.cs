namespace Fonoteca.OpenSubsonic.Protocol;

public enum SubsonicErrorCode
{
    Generic = 0,
    MissingParameter = 10,
    ClientTooOld = 20,
    ServerTooOld = 30,
    WrongCredentials = 40,
    TokenAuthenticationNotSupported = 41,
    AuthenticationMechanismNotSupported = 42,
    ConflictingAuthenticationMechanisms = 43,
    InvalidApiKey = 44,
    NotAuthorized = 50,
    NotFound = 70,
}

/// <summary>A failure the client is told about, in the protocol's own terms.</summary>
public sealed class SubsonicException(SubsonicErrorCode code, string message) : Exception(message)
{
    public SubsonicErrorCode Code { get; } = code;

    public static SubsonicException MissingParameter(string name) =>
        new(SubsonicErrorCode.MissingParameter, $"Required parameter is missing: {name}");

    public static SubsonicException NotAuthorized() =>
        new(SubsonicErrorCode.NotAuthorized, "Not authorised for this operation.");

    public static SubsonicException NotFound(string what) => new(SubsonicErrorCode.NotFound, $"{what} not found.");
}
