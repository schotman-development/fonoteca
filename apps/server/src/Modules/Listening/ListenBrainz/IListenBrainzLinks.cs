using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening.ListenBrainz;

/// <summary>Which ListenBrainz an account sends its plays to. At most one each.</summary>
public interface IListenBrainzLinks
{
    Task<ListenBrainzLink?> FindAsync(Account account, CancellationToken cancellationToken);

    /// <summary>
    /// Links the account to the ListenBrainz user the token belongs to, replacing any link it had. Plays
    /// from before this are not sent. Null where ListenBrainz does not know the token.
    /// </summary>
    Task<ListenBrainzLink?> LinkAsync(Account account, string token, CancellationToken cancellationToken);

    Task UnlinkAsync(Account account, CancellationToken cancellationToken);
}

/// <summary>The token is not here: it goes out with plays and nowhere else.</summary>
public sealed record ListenBrainzLink(string User);

/// <summary>Takes what ListenBrainz holds of a linked account into what is kept here.</summary>
public interface IListenBrainzImport
{
    /// <summary>
    /// Adds the account's listens of songs the library holds as plays, and its loved recordings as hearts,
    /// matching by recording id. Running it again adds nothing already there. A listen is a play already
    /// kept where the same song was played in the same second. Null where the account has no link.
    /// </summary>
    Task<ListenBrainzImportResult?> ImportAsync(Account account, CancellationToken cancellationToken);
}

public sealed record ListenBrainzImportResult(int ListensRead, int PlaysAdded, int LovesRead, int LovesMatched);

/// <summary>What the host runs for as long as the server does, to send plays to the accounts' ListenBrainz.</summary>
public interface IListenBrainzRelay
{
    /// <summary>Returns once cancelled.</summary>
    Task RunAsync(CancellationToken cancellationToken);
}
