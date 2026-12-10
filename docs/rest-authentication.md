# REST authentication and the anonymous operation

What this library owns of the spec's anonymous operation (`catalog.md` OT-CAT-120 and OT-CAT-121,
`session.md` OT-SES-226, OT-SES-316 and OT-SES-830), and what it leaves to the host. The rules are those of
spec commit `abfab399d5907009cdf3e29795ae3431cd674554`; the tests read the conformance fixture from the
spec checkout that `OPENTRANSPORT_SPEC` names (see `AGENTS.md`), at that commit or a later one.

## The two authoring forms

| Form | Anonymous when | Projected to |
| --- | --- | --- |
| A REST endpoint (`IEndpoint`) | `Roles` is `null` | OpenAPI `security: []` (a role set: the bearer requirement and `x-roles`); the route is mapped `AllowAnonymous()` (a role set: `RequireAuthorization` with the role policy) |
| A hub operation (`IHubOperation`) | `IsAnonymous => true` | catalog `security: { "anonymous": true }` on that operation |

A hub operation is never anonymous by inference: a hub or a service with `Roles` null does not make
its operations anonymous, and `IsAnonymous` defaults to false. The marker is a constant (`OE0031`
otherwise). The generator refuses what the catalog check refuses: a `push` (`OE0035`), an operation
of an `IRecordHub` (`OE0036`) and an operation whose effective `Roles` (the hub's own, else the
service's) are not empty (`OE0037`). A service's gate is lifted with `Roles => []` on the hub that
holds the anonymous operations. Hub operations are catalog-only in this library: the REST handler
and the OpenAPI operation of an endpoint come from `IEndpoint`.

## The host contract for the `Authorization` header

This library registers no authentication handler and no middleware. The host adds authentication
(`AddAuthentication`, `UseAuthentication`, `UseAuthorization`) and owns the validation of the token.
On an anonymous endpoint the library judges the form of the header and honours a failed
authentication (below). The spec's rule (OT-SES-830) is:

- No `Authorization` header: the request is anonymous. An anonymous operation is served; any other
  operation answers 401 `unauthenticated` with `WWW-Authenticate: Bearer`. The library supplies the
  mapping: an endpoint with `Roles` null is mapped `AllowAnonymous()` and so is reachable without a
  token, one with roles is mapped `RequireAuthorization` and is not (`AnonymousRestSecurityTests`).
  The 401 response and its `WWW-Authenticate` header come from the host's authentication challenge,
  not from this library.
- An `Authorization` header that is present is judged on every operation, an anonymous one
  included. The one accepted form is a single header field whose value is exactly `Bearer`, one
  space and a non-empty b64token. Any other value, a second `Authorization` header and a token the
  server refuses (an expired token is refused) are 401 `unauthenticated` with
  `WWW-Authenticate: Bearer`, never a fall back to anonymous.

With the stock ASP.NET Core pipeline a request with a refused token reaches an allow-anonymous
endpoint as an unauthenticated user. So every endpoint the library maps `AllowAnonymous()` (a REST
endpoint with `Roles` null, whether the dynamic or the generated path registered it) is wrapped by
one gate (`Runtime/AnonymousCredentialGate`), which runs before the handler binds or reads anything
and answers 401 `unauthenticated` (`application/problem+json`, `WWW-Authenticate: Bearer`) for:

- an `Authorization` header that is not the one accepted form above (another scheme, `Bearer` with no
  token or with two spaces, another letter case, a list, a second header field); and
- a header of the accepted form for which the host's default authenticate scheme reports a failure
  (`AuthenticateResult.Failure`, what a bearer handler returns for an expired or refused token).

What stays the host's: validating the token. The gate asks the default authenticate scheme once more
(the handler of a request keeps its result, so a bearer handler does not validate twice), only when a
header is present. It lets a well-formed header through when the answer is not a failure: a handler
that answers "no result" (it does not handle the header, for example a cookie scheme is the default and
bearer is a second scheme), a host with schemes but no default, and a host with no authentication
scheme at all have nothing refused, so the credential is ignored there. The default authenticate
scheme of a host that serves anonymous operations has to be its bearer scheme, and its handler has to
fail, not answer "no result", for a token it refuses. An endpoint with roles is judged by the host's challenge as before
(`AnonymousRestSecurityTests`, `A_present_header_the_spec_refuses_is_401_on_the_anonymous_operation`).
