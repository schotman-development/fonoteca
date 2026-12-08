# WebApi

The JSON API under `/api` that the web client uses: sign-in with a cookie session, the signed-in
account (password, API keys, picture, ListenBrainz), account administration and the library scan.
Other programs use OpenSubsonic with an API key; a key is not accepted here.

`Session/` holds the sign-in routes, the cookie (HttpOnly, SameSite=Strict, path `/api`, 30 days, sliding)
and the two filters every route has: `SameSiteOnlyFilter` refuses a change made by a page of another
site (by `Sec-Fetch-Site`, else `Origin`), and `SignedInFilter` closes everything but sign-in to a visitor
with no session. `Accounts/` is the signed-in account and, for an administrator, every account;
`Library/` is the scan. A route that changes something names the role it needs: administration takes
`admin`, a scan `admin` or `settings`, a password change `settings`. Wrong passwords count in
`SignInLimiter`, shared with OpenSubsonic, and a lockout is answered as a wrong password.

It has no options of its own. The host registers what it needs of the Listening and Library modules
(listed on `WebApiSurface`) and calls `MapWebApi`.

Its tests run the surface on an in-memory server over a real Listening module and a PostgreSQL in podman
(`systemctl --user enable --now podman.socket`), from `apps/server`:

```sh
dotnet run --project tests/Fonoteca.WebApi.Tests
```
