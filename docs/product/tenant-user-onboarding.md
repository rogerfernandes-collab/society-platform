# Tenant user onboarding

Product Admins and initial Tenant Admins are created manually in Keycloak. The Product Admin provisions the tenant and initial admin invitation. The initial admin signs in at /onboarding and accepts the invitation.

## Regular users

1. A Tenant Admin opens User administration and enters the user's name, email and accounting access.
2. The browser generates a temporary password. The API saves an invitation and an encrypted provisioning outbox record in one transaction.
3. The publisher sends the job to RabbitMQ. The worker creates the Keycloak identity and requires a password change at first login. Failed attempts are retried up to five times.
4. Keep the page open until it displays the login details. Copy them and share them through a secure channel. The password is held in page memory and cannot be retrieved later.
5. The user opens /onboarding, signs in, changes the password and accepts the invitation.

An existing verified Keycloak identity is reused without changing its password. Its owner signs in with existing credentials. Unverified existing identities require manual investigation. If the handoff is lost after creation, use Keycloak administration to reset the temporary password securely.

## Local setup

With Docker dependencies running, run `./scripts/configure-local-identity-provisioner.ps1` from the repository root. This configures a dedicated local Keycloak service account, management roles and the Keycloak 26.8 `kc-admin-api` scope. Run the Tenant Management API, provisioning worker, gateway and Angular app in Development.

The API and worker must share `IdentityProvisioning:EncryptionKey` as a base64-encoded 32-byte key. Development settings contain local-only values. For deployment, inject the key and Keycloak client secret from a secrets manager, use HTTPS and restrict service-account permissions. Never log or share temporary passwords in ordinary messages.
