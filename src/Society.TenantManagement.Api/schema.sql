CREATE TABLE IF NOT EXISTS tenant_entity_types (
    entity_type_id smallint PRIMARY KEY,
    code text NOT NULL UNIQUE,
    display_name text NOT NULL
);
INSERT INTO tenant_entity_types VALUES (1, 'trust', 'Trust'), (2, 'society', 'Society')
ON CONFLICT (entity_type_id) DO NOTHING;

CREATE TABLE IF NOT EXISTS tenant_statuses (
    tenant_status_id smallint PRIMARY KEY,
    code text NOT NULL UNIQUE,
    display_name text NOT NULL
);
INSERT INTO tenant_statuses VALUES
    (1, 'pending', 'Pending setup'), (2, 'active', 'Active'), (3, 'disabled', 'Disabled')
ON CONFLICT (tenant_status_id) DO NOTHING;

CREATE TABLE IF NOT EXISTS tenant_provisioning_states (
    provisioning_state_id smallint PRIMARY KEY,
    code text NOT NULL UNIQUE,
    display_name text NOT NULL
);
INSERT INTO tenant_provisioning_states VALUES
    (1, 'pending', 'Pending'), (2, 'complete', 'Complete'), (3, 'failed', 'Failed')
ON CONFLICT (provisioning_state_id) DO NOTHING;

CREATE TABLE IF NOT EXISTS provisioning_event_types (
    event_type_id smallint PRIMARY KEY,
    code text NOT NULL UNIQUE
);
INSERT INTO provisioning_event_types VALUES (1, 'tenant-created')
ON CONFLICT (event_type_id) DO NOTHING;

CREATE TABLE IF NOT EXISTS tenant_access_levels (
    access_level_id smallint PRIMARY KEY,
    code text NOT NULL UNIQUE,
    display_name text NOT NULL
);
INSERT INTO tenant_access_levels VALUES (1, 'read-only', 'Read-only'), (2, 'write', 'Write')
ON CONFLICT (access_level_id) DO NOTHING;

CREATE TABLE IF NOT EXISTS invitation_statuses (
    invitation_status_id smallint PRIMARY KEY,
    code text NOT NULL UNIQUE,
    display_name text NOT NULL
);
INSERT INTO invitation_statuses VALUES
    (1, 'pending', 'Pending'), (2, 'accepted', 'Accepted'), (3, 'expired', 'Expired'), (4, 'revoked', 'Revoked')
ON CONFLICT (invitation_status_id) DO NOTHING;

CREATE TABLE IF NOT EXISTS membership_statuses (
    membership_status_id smallint PRIMARY KEY,
    code text NOT NULL UNIQUE,
    display_name text NOT NULL,
    grants_access boolean NOT NULL
);
INSERT INTO membership_statuses VALUES (1, 'active', 'Active', true), (2, 'disabled', 'Disabled', false)
ON CONFLICT (membership_status_id) DO NOTHING;

CREATE TABLE IF NOT EXISTS product_admin_assignments (
    identity_subject text PRIMARY KEY,
    created_at timestamptz NOT NULL DEFAULT now(),
    is_enabled boolean NOT NULL DEFAULT true
);

CREATE TABLE IF NOT EXISTS tenants (
    tenant_id uuid PRIMARY KEY,
    name varchar(160) NOT NULL,
    entity_type_id smallint NOT NULL REFERENCES tenant_entity_types(entity_type_id),
    tenant_status_id smallint NOT NULL REFERENCES tenant_statuses(tenant_status_id),
    created_at timestamptz NOT NULL,
    created_by_subject text NOT NULL,
    initial_admin_email varchar(254) NOT NULL,
    accounting_provisioning_state smallint NOT NULL DEFAULT 1 REFERENCES tenant_provisioning_states(provisioning_state_id),
    CONSTRAINT ck_tenant_name_not_blank CHECK (length(trim(name)) > 0)
);
CREATE INDEX IF NOT EXISTS ix_tenants_created_at ON tenants(created_at DESC);

CREATE TABLE IF NOT EXISTS processed_messages (
    message_id uuid PRIMARY KEY,
    consumer_name text NOT NULL,
    processed_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS provisioning_outbox (
    message_id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL REFERENCES tenants(tenant_id),
    event_type smallint NOT NULL REFERENCES provisioning_event_types(event_type_id),
    created_at timestamptz NOT NULL DEFAULT now(),
    dispatched_at timestamptz NULL
);
CREATE INDEX IF NOT EXISTS ix_provisioning_outbox_pending
    ON provisioning_outbox(created_at) WHERE dispatched_at IS NULL;
ALTER TABLE provisioning_outbox ADD COLUMN IF NOT EXISTS attempts integer NOT NULL DEFAULT 0;
ALTER TABLE provisioning_outbox ADD COLUMN IF NOT EXISTS next_attempt_at timestamptz NOT NULL DEFAULT now();
ALTER TABLE provisioning_outbox ADD COLUMN IF NOT EXISTS last_error text NULL;
ALTER TABLE provisioning_outbox ADD COLUMN IF NOT EXISTS published_at timestamptz NULL;
ALTER TABLE provisioning_outbox ADD COLUMN IF NOT EXISTS traceparent text NULL;

CREATE TABLE IF NOT EXISTS tenant_invitations (
    invitation_id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL REFERENCES tenants(tenant_id),
    email varchar(254) NOT NULL,
    access_level_id smallint NOT NULL DEFAULT 2 REFERENCES tenant_access_levels(access_level_id),
    tenant_admin boolean NOT NULL DEFAULT true,
    invitation_state smallint NOT NULL DEFAULT 1 REFERENCES invitation_statuses(invitation_status_id),
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by_subject text NULL,
    accepted_by_subject text NULL,
    accepted_at timestamptz NULL
);
ALTER TABLE tenant_invitations ADD COLUMN IF NOT EXISTS created_by_subject text NULL;
ALTER TABLE tenant_invitations ADD COLUMN IF NOT EXISTS accepted_by_subject text NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ux_tenant_invitations_pending_email
    ON tenant_invitations(tenant_id, lower(email)) WHERE invitation_state = 1;

CREATE TABLE IF NOT EXISTS tenant_memberships (
    tenant_id uuid NOT NULL REFERENCES tenants(tenant_id),
    identity_subject text NOT NULL,
    email varchar(254) NULL,
    access_level_id smallint NOT NULL REFERENCES tenant_access_levels(access_level_id),
    tenant_admin boolean NOT NULL DEFAULT false,
    membership_status_id smallint NOT NULL DEFAULT 1 REFERENCES membership_statuses(membership_status_id),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    disabled_at timestamptz NULL,
    disabled_by_subject text NULL,
    PRIMARY KEY (tenant_id, identity_subject)
);
ALTER TABLE tenant_memberships ADD COLUMN IF NOT EXISTS email varchar(254) NULL;
ALTER TABLE tenant_memberships ADD COLUMN IF NOT EXISTS updated_at timestamptz NOT NULL DEFAULT now();
ALTER TABLE tenant_memberships ADD COLUMN IF NOT EXISTS disabled_at timestamptz NULL;
ALTER TABLE tenant_memberships ADD COLUMN IF NOT EXISTS disabled_by_subject text NULL;
CREATE INDEX IF NOT EXISTS ix_tenant_memberships_subject ON tenant_memberships(identity_subject);

ALTER TABLE tenant_invitations ADD COLUMN IF NOT EXISTS provisioned_subject text NULL;
CREATE TABLE IF NOT EXISTS identity_provisioning_outbox (
    invitation_id uuid PRIMARY KEY REFERENCES tenant_invitations(invitation_id),
    tenant_id uuid NOT NULL REFERENCES tenants(tenant_id),
    first_name varchar(100) NOT NULL,
    last_name varchar(100) NOT NULL,
    encrypted_password text NULL,
    attempts integer NOT NULL DEFAULT 0,
    next_attempt_at timestamptz NOT NULL DEFAULT now(),
    published_at timestamptz NULL,
    completed_at timestamptz NULL,
    failed_at timestamptz NULL
);
ALTER TABLE identity_provisioning_outbox ADD COLUMN IF NOT EXISTS identity_created boolean NULL;
ALTER TABLE identity_provisioning_outbox ADD COLUMN IF NOT EXISTS traceparent text NULL;
