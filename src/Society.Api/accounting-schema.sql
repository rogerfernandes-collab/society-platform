CREATE TABLE IF NOT EXISTS accounting_tenants (
    tenant_id uuid PRIMARY KEY,
    created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS processed_messages (
    message_id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    consumer_name text NOT NULL,
    processed_at timestamptz NOT NULL DEFAULT now()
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
  FOREACH tbl IN ARRAY ARRAY['accounting_tenants','processed_messages','tenant_profiles','tenant_addresses','tenant_contacts','tenant_registrations'] LOOP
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

-- Controlled chart catalogs and tenant chart. Catalog codes are immutable application references.
CREATE TABLE IF NOT EXISTS account_types (
    code varchar(20) PRIMARY KEY, normal_side char(1) NOT NULL CHECK (normal_side IN ('D','C'))
);
INSERT INTO account_types VALUES ('asset','D'),('liability','C'),('fund','C'),('income','C'),('expense','D')
ON CONFLICT DO NOTHING;

CREATE TABLE IF NOT EXISTS account_classifications (
    code varchar(40) PRIMARY KEY, name varchar(160) NOT NULL, account_type varchar(20) NOT NULL REFERENCES account_types(code),
    UNIQUE(code,account_type)
);
ALTER TABLE account_classifications ADD COLUMN IF NOT EXISTS normal_side char(1) CHECK (normal_side IN ('D','C'));
INSERT INTO account_classifications(code,name,account_type,normal_side)
SELECT v.code,v.name,v.account_type,CASE WHEN v.code='accumulated-depreciation' THEN 'C' ELSE t.normal_side END
FROM (VALUES
('cash','Cash in hand','asset'),
('bank','Bank account','asset'),
('fixed-deposit','Fixed deposits','asset'),
('debtors','Sundry debtors','asset'),
('advances','Advances / balance with treasurer','asset'),
('tds','TDS receivable','asset'),
('inventory','Stock / inventory','asset'),
('furniture','Furniture and fixtures','asset'),
('accumulated-depreciation','Accumulated depreciation','asset'),
('tax-payable','Duties and taxes payable','liability'),
('creditors','Sundry creditors / payables','liability'),
('loans','Loans payable','liability'),
('corpus','Corpus / trust fund','fund'),
('life-membership-fund','Life membership fund','fund'),
('accumulated-results','Accumulated surplus / deficit','fund'),
('donations','General donations','income'),
('annual-membership','Annual membership receipts','income'),
('life-membership','Life membership receipts','income'),
('grants','Grants','income'),
('bank-interest','Bank interest','income'),
('fd-interest','Fixed-deposit interest','income'),
('programme-receipts','Programme / service receipts','income'),
('other-income','Other income','income'),
('programme-expense','Programme / object expenditure','expense'),
('salaries','Salaries and honoraria','expense'),
('meetings','AGM and meeting expenses','expense'),
('maintenance','Office maintenance','expense'),
('printing','Printing and stationery','expense'),
('travel','Travel','expense'),
('utilities','Utilities','expense'),
('bank-charges','Bank charges','expense'),
('reimbursement','Reimbursement','expense')
) AS v(code,name,account_type) JOIN account_types t ON t.code=v.account_type
ON CONFLICT DO NOTHING;

UPDATE account_classifications c SET normal_side = CASE WHEN c.code = 'accumulated-depreciation' THEN 'C' ELSE t.normal_side END
FROM account_types t WHERE c.account_type=t.code AND c.normal_side IS NULL;
ALTER TABLE account_classifications ALTER COLUMN normal_side SET NOT NULL;

CREATE TABLE IF NOT EXISTS account_report_groups (
    code varchar(40) PRIMARY KEY, name varchar(160) NOT NULL, account_type varchar(20) NOT NULL REFERENCES account_types(code),
    UNIQUE(code,account_type)
);
INSERT INTO account_report_groups(code,name,account_type) SELECT code,name,account_type FROM account_classifications
ON CONFLICT DO NOTHING;

CREATE TABLE IF NOT EXISTS transaction_type_master (code varchar(20) PRIMARY KEY);
INSERT INTO transaction_type_master VALUES ('INCOME'),('EXPENSE'),('TRANSFER') ON CONFLICT DO NOTHING;

CREATE TABLE IF NOT EXISTS chart_seed_accounts (
    code varchar(20) PRIMARY KEY, name varchar(160) NOT NULL,
    classification varchar(40) NOT NULL REFERENCES account_classifications(code),
    is_postable boolean NOT NULL, is_system_controlled boolean NOT NULL
);
INSERT INTO chart_seed_accounts VALUES
('1110','Cash in hand','cash',true,false),
('1210','Bank account','bank',true,false),
('1310','Fixed deposits','fixed-deposit',true,false),
('1410','Sundry debtors','debtors',true,false),
('1420','Advances / balance with treasurer','advances',true,false),
('1510','TDS receivable','tds',true,false),
('1610','Stock / inventory','inventory',true,false),
('1710','Furniture and fixtures','furniture',true,false),
('1790','Accumulated depreciation','accumulated-depreciation',true,false),
('2110','Duties and taxes payable','tax-payable',true,false),
('2210','Sundry creditors / payables','creditors',true,false),
('2310','Loans payable','loans',true,false),
('3110','Corpus / trust fund','corpus',true,false),
('3210','Life membership fund','life-membership-fund',true,false),
('3310','Accumulated surplus / deficit','accumulated-results',false,true),
('4110','General donations','donations',true,false),
('4210','Annual membership receipts','annual-membership',true,false),
('4220','Life membership receipts','life-membership',false,true),
('4310','Grants','grants',true,false),
('4410','Bank interest','bank-interest',true,false),
('4420','Fixed-deposit interest','fd-interest',true,false),
('4510','Programme / service receipts','programme-receipts',true,false),
('4900','Other income','other-income',true,false),
('5110','Programme / object expenditure','programme-expense',true,false),
('5210','Salaries and honoraria','salaries',true,false),
('5310','AGM and meeting expenses','meetings',true,false),
('5410','Office maintenance','maintenance',true,false),
('5510','Printing and stationery','printing',true,false),
('5610','Travel','travel',true,false),
('5710','Utilities','utilities',true,false),
('5810','Bank charges','bank-charges',true,false),
('5910','Reimbursement','reimbursement',true,false)
ON CONFLICT DO NOTHING;

CREATE TABLE IF NOT EXISTS tenant_chart_state (
    tenant_id uuid PRIMARY KEY REFERENCES accounting_tenants(tenant_id), seeded_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS ledger_accounts (
    tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id), account_id uuid NOT NULL,
    code varchar(20) NOT NULL, name varchar(160) NOT NULL, account_type varchar(20) NOT NULL,
    classification varchar(40) NOT NULL, report_group varchar(40) NOT NULL,
    is_postable boolean NOT NULL, is_active boolean NOT NULL, is_deleted boolean NOT NULL DEFAULT false,
    is_system_controlled boolean NOT NULL DEFAULT false, version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY(tenant_id,account_id), UNIQUE(tenant_id,code),
    FOREIGN KEY(classification,account_type) REFERENCES account_classifications(code,account_type),
    FOREIGN KEY(report_group,account_type) REFERENCES account_report_groups(code,account_type),
    CHECK (NOT is_deleted OR (NOT is_active AND NOT is_postable)),
    CHECK (is_active OR NOT is_postable), CHECK (version >= 1)
);
CREATE TABLE IF NOT EXISTS tenant_transaction_account_defaults (
    tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id),
    transaction_type varchar(20) NOT NULL REFERENCES transaction_type_master(code),
    role varchar(20) NOT NULL CHECK (role IN ('settlement','allocation','destination')),
    account_id uuid NOT NULL,
    PRIMARY KEY(tenant_id,transaction_type,role),
    FOREIGN KEY(tenant_id,account_id) REFERENCES ledger_accounts(tenant_id,account_id),
    CHECK ((transaction_type='TRANSFER' AND role IN ('settlement','destination')) OR
           (transaction_type IN ('INCOME','EXPENSE') AND role IN ('settlement','allocation')))
);
DO $$
DECLARE tbl text;
BEGIN
  FOREACH tbl IN ARRAY ARRAY['tenant_chart_state','ledger_accounts','tenant_transaction_account_defaults'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', tbl);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', tbl);
    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %I', tbl);
    EXECUTE format('CREATE POLICY tenant_isolation ON %I USING (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid)', tbl);
  END LOOP;
END $$;

-- Posted journal foundation. Phase 2C creates opening entries only.
CREATE TABLE IF NOT EXISTS journal_entry_kinds (code varchar(20) PRIMARY KEY);
INSERT INTO journal_entry_kinds VALUES ('opening') ON CONFLICT DO NOTHING;
CREATE TABLE IF NOT EXISTS journal_entries (
    tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id),
    journal_id uuid NOT NULL, entry_kind varchar(20) NOT NULL REFERENCES journal_entry_kinds(code),
    entry_date date NOT NULL, zero_balances boolean NOT NULL DEFAULT false,
    posted_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY(tenant_id,journal_id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_opening_journal_year ON journal_entries(tenant_id,entry_date) WHERE entry_kind='opening';
CREATE TABLE IF NOT EXISTS journal_lines (
    tenant_id uuid NOT NULL, journal_id uuid NOT NULL, line_number integer NOT NULL CHECK (line_number > 0),
    account_id uuid NOT NULL, debit numeric(18,4) NOT NULL DEFAULT 0, credit numeric(18,4) NOT NULL DEFAULT 0,
    PRIMARY KEY(tenant_id,journal_id,line_number), UNIQUE(tenant_id,journal_id,account_id),
    FOREIGN KEY(tenant_id,journal_id) REFERENCES journal_entries(tenant_id,journal_id),
    FOREIGN KEY(tenant_id,account_id) REFERENCES ledger_accounts(tenant_id,account_id),
    CHECK ((debit > 0 AND credit = 0) OR (credit > 0 AND debit = 0))
);
DO $$
DECLARE tbl text;
BEGIN
  FOREACH tbl IN ARRAY ARRAY['journal_entries','journal_lines'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', tbl);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', tbl);
    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %I', tbl);
    EXECUTE format('CREATE POLICY tenant_isolation ON %I USING (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid)', tbl);
  END LOOP;
END $$;
