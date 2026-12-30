# REST authentication and the anonymous operation

What this library owns of the spec's anonymous operation (`catalog.md` OT-CAT-120, OT-CAT-121,
and OT-CAT-122, `session.md` OT-SES-226, OT-SES-316 and OT-SES-830), and what it leaves to the
host. The rules are those of spec commit `20b65f2329d58bbca6fe35d70e1ee86fb0b49af1` (`C32`); the
tests read the conformance fixture from the spec checkout that `OPENTRANSPORT_SPEC` names (see
`AGENTS.md`), at that commit or a later one.

## The two authoring forms

| Form | Anonymous when | Projected to |
| --- | --- | --- |
| A REST endpoint (`IEndpoint`) | `Roles` is `null` | OpenAPI `security: []` (a role set: the bearer requirement and `x-roles`); the route is mapped `AllowAnonymous()` (a role set: `RequireAuthorization` with the role policy) |
| A hub operation (`IHubOperation`) | `IsAnonymous => true` | catalog `security: { "roles": null }` on that operation |

A hub operation is never anonymous by inference: omitted service security and `Roles => []` are
deny-all (unmarked operations under `Roles => []`, or under `Roles => null` on both hub and
service, are denied to everyone), and `IsAnonymous` defaults to false. The marker is a constant
(`OE0031` otherwise). The generator refuses `push` (`OE0035`, `OT-CAT-120`) and operations of an
`IRecordHub` (`OE0036`, `OT-CAT-120`) as the catalog check does, and adds a fail-closed
OpenEndpoints authoring restriction (`OE0037`) refusing `IsAnonymous => true` when the operation's
effective `Roles` (the hub's own, else the service's) are non-empty. A service's role gate is
lifted with `Roles => []` on the hub that holds the anonymous operations. Hub operations are
catalog-only in this library: the REST handler and the OpenAPI operation of an endpoint come from
`IEndpoint`.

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
endpoint as an unauthenticated user, and stock bearer middleware accepts forms the spec refuses
(`bearer x`, `Bearer  x`). So every REST endpoint the library maps is wrapped by one gate
(`Runtime/CredentialGate`, whichever path, dynamic or generated, registered it), which runs before the
handler binds or reads anything and answers 401 `unauthenticated` (`application/problem+json`,
`WWW-Authenticate: Bearer`) for:

- an `Authorization` header that is not the one accepted form above (another scheme, `Bearer` with no
  token or with two spaces, another letter case, a list, a second header field), on every endpoint;
  and
- on an endpoint that allows anonymous callers (`Roles` null), a header of the accepted form for
  which the host's default authenticate scheme did not succeed: a failure
  (`AuthenticateResult.Failure`, what a bearer handler returns for an expired or refused token) and
  "no result" (the handler does not handle the header, for example a cookie scheme is the default and
  bearer is a second scheme). A server does not ignore a credential it was given.

What stays the host's: validating the token. The gate asks the default authenticate scheme once more
(the handler of a request keeps its result, so a bearer handler does not validate twice), only when a
header is present on an anonymous endpoint. A host with no authentication scheme at all, or with
schemes but no default one, cannot validate the credential, so the gate fails closed and answers 401
`unauthenticated` (`WWW-Authenticate: Bearer`, `Cache-Control: no-store`) on an anonymous endpoint —
a server does not ignore a credential it was given (OT-SES-830). The default authenticate scheme of a
host that serves anonymous operations has to be its bearer scheme. An endpoint with roles leaves the
token, and a refused one, to the host's challenge (`AnonymousRestSecurityTests`).

The gate is part of the endpoint, so whatever answers before the endpoint answers before the gate
judges the credentials, where OT-SES-803 judges them before the roles and the body. The two that matter
here are the host's authorization middleware (a request to an endpoint with roles that has both a header
the spec refuses and too few roles is answered 403, not 401) and anything the host puts in front of the
endpoint (a rate limiter's 429, a cache that serves a stored answer for a request with an `Authorization`
header). A host that wants the spec's order places its own credential check ahead of `UseAuthorization`.
Every response started by the endpoint for a request carrying an `Authorization` header (200
responses, problem responses, and the gate's 401) carries `Cache-Control: no-store` (OT-SES-833),
except Kestrel's bare 500 after an unhandled exception, which does not invoke
`HttpResponse.OnStarting`. Responses written before the endpoint runs (the host's own challenge 401,
forbid 403, or rate-limit 429) never reach the gate, so the host must set `Cache-Control: no-store`
on them.
