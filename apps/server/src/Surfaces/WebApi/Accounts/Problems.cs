using System.Text;
using Fonoteca.Listening.Accounts;
using Microsoft.AspNetCore.Http;

namespace Fonoteca.WebApi.Accounts;

internal static class Problems
{
    public const int MaximumUsernameLength = 100;
    public const int MaximumPasswordBytes = 1024;

    public static IResult Refused(int status, string title) => Results.Problem(statusCode: status, title: title);

    public static IResult Forbidden() => Refused(StatusCodes.Status403Forbidden, "The account may not do this");

    public static bool Has(Account account, AccountRoles role) => account.Roles.HasFlag(role);

    public static IResult? ValidUsername(string? username) =>
        string.IsNullOrWhiteSpace(username) || username.Contains('\0')
            ? Refused(StatusCodes.Status400BadRequest, "A username is needed")
            : username.EnumerateRunes().Count() > MaximumUsernameLength
                ? Refused(StatusCodes.Status400BadRequest, $"A username is at most {MaximumUsernameLength} characters")
                : null;

    public static IResult? ValidPassword(string? password) =>
        string.IsNullOrEmpty(password) || password.Contains('\0') || Encoding.UTF8.GetByteCount(password) > MaximumPasswordBytes
            ? Refused(StatusCodes.Status400BadRequest, "A password is needed, without NUL, of at most 1024 bytes")
            : null;

    public static IResult Change(AccountChange change) =>
        change switch
        {
            AccountChange.Done => Results.NoContent(),
            AccountChange.NotFound => Refused(StatusCodes.Status404NotFound, "No such account"),
            AccountChange.NameTaken => Refused(StatusCodes.Status409Conflict, "The name is taken"),
            _ => Refused(StatusCodes.Status409Conflict, "There must stay an administrator"),
        };
}
