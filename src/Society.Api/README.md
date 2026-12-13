# Society.Api

ASP.NET Core API composition root. The API validates Keycloak JWT bearer access tokens using the configured OIDC authority and `society-api` audience. Liveness/readiness and scaffold endpoints remain public; `GET /api/v1/auth/me` is protected and provides a small authenticated-principal smoke-test endpoint. It does not yet load Product Admin roles or tenant memberships from Tenant Management. Tenant and Product Admin routes, authorization policies, and OpenAPI contracts are pending.
