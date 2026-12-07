# REST authentication and the anonymous operation

What this library owns of the spec's anonymous operation (`catalog.md` OT-CAT-120 and OT-CAT-121,
`session.md` OT-SES-226, OT-SES-316 and OT-SES-830), and what it leaves to the host. The rules are those of
spec commit `4e2fc8f8d74ee4cd85a4efb125c760b6139e874c`; the tests read the conformance fixture from the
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
(`AddAuthentication`, `UseAuthentication`, `UseAuthorization`) and owns the judgment of the header.
The spec's rule (OT-SES-830) is:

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

The second rule is the host's. With the stock ASP.NET Core pipeline a request with a refused token
reaches an allow-anonymous endpoint as an unauthenticated user, so a host that serves an anonymous
operation has to answer 401 for a present header whose authentication failed. This library does not
do it and no test of this repository covers it: issue OpenEndpoints-archive#53 records the gap and the options.
