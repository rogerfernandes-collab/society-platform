CREATE TABLE IF NOT EXISTS accounting_tenants (
    tenant_id uuid PRIMARY KEY,
    created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS tenant_profiles (
    tenant_id uuid PRIMARY KEY REFERENCES accounting_tenants(tenant_id),
    display_name varchar(160) NOT NULL,
    entity_type varchar(20) NOT NULL CHECK (entity_type IN ('trust', 'society')),
    updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS registration_types (
    registration_type_id smallint PRIMARY KEY,
    code varchar(40) NOT NULL UNIQUE,
    display_name varchar(120) NOT NULL
);
INSERT INTO registration_types VALUES
    (1, 'maharashtra-society', 'Maharashtra Society'),
    (2, 'maharashtra-public-trust', 'Maharashtra Public Trust'),
    (3, 'maharashtra-private-trust', 'Maharashtra Private Trust')
ON CONFLICT (registration_type_id) DO NOTHING;

CREATE TABLE IF NOT EXISTS tenant_addresses (
    tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id),
    address_id uuid NOT NULL,
    address_kind varchar(30) NOT NULL,
    address_line_1 varchar(200) NOT NULL,
    address_line_2 varchar(200),
    city varchar(100) NOT NULL,
    state varchar(100) NOT NULL,
    postal_code varchar(20) NOT NULL,
    country varchar(100) NOT NULL DEFAULT 'India',
    PRIMARY KEY (tenant_id, address_id)
);

CREATE TABLE IF NOT EXISTS tenant_contacts (
    tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id),
    contact_id uuid NOT NULL,
    contact_kind varchar(30) NOT NULL,
    name varchar(160) NOT NULL,
    email varchar(254),
    phone varchar(30),
    PRIMARY KEY (tenant_id, contact_id)
);

CREATE TABLE IF NOT EXISTS tenant_registrations (
    tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id),
    registration_id uuid NOT NULL,
    registration_type_id smallint NOT NULL REFERENCES registration_types(registration_type_id),
    registration_number varchar(100) NOT NULL,
    registering_authority varchar(160) NOT NULL,
    registration_date date NOT NULL,
    PRIMARY KEY (tenant_id, registration_id)
);

DO $$
DECLARE tbl text;
BEGIN
  FOREACH tbl IN ARRAY ARRAY['accounting_tenants','tenant_profiles','tenant_addresses','tenant_contacts','tenant_registrations'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', tbl);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', tbl);
    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %I', tbl);
    EXECUTE format('CREATE POLICY tenant_isolation ON %I USING (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid)', tbl);
  END LOOP;
END $$;

CREATE TABLE IF NOT EXISTS tenant_accounting_settings (
    tenant_id uuid PRIMARY KEY REFERENCES accounting_tenants(tenant_id),
    financial_year_start_month smallint NOT NULL DEFAULT 4,
    financial_year_start_day smallint NOT NULL DEFAULT 1,
    amount_decimal_places smallint NOT NULL DEFAULT 2 CHECK (amount_decimal_places IN (2,4)),
    commenced_financial_year_start date NULL,
    financial_year_locked boolean NOT NULL DEFAULT false,
    version bigint NOT NULL DEFAULT 1 CHECK (version >= 1),
    currency char(3) NOT NULL DEFAULT 'INR' CHECK (currency = 'INR'),
    accounting_basis text NOT NULL DEFAULT 'cash' CHECK (accounting_basis = 'cash'),
    updated_at timestamptz NOT NULL DEFAULT now(),
    CHECK (financial_year_start_month BETWEEN 1 AND 12 AND financial_year_start_day BETWEEN 1 AND
        CASE financial_year_start_month WHEN 2 THEN 28 WHEN 4 THEN 30 WHEN 6 THEN 30
        WHEN 9 THEN 30 WHEN 11 THEN 30 ELSE 31 END)
);
ALTER TABLE tenant_accounting_settings ENABLE ROW LEVEL SECURITY;
ALTER TABLE tenant_accounting_settings FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation ON tenant_accounting_settings;
CREATE POLICY tenant_isolation ON tenant_accounting_settings
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
