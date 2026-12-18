-- Applied by the Accounting ledger migration runner after the base schema.
CREATE TABLE ledger_transactions (
    tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id),
    transaction_id uuid NOT NULL,
    transaction_date date NOT NULL,
    transaction_type varchar(20) NOT NULL REFERENCES transaction_type_master(code),
    amount numeric(18,4) NOT NULL CHECK (amount > 0),
    description varchar(1000) NOT NULL CHECK (length(trim(description)) > 0),
    settlement_account_id uuid NOT NULL,
    destination_account_id uuid NULL,
    status varchar(20) NOT NULL DEFAULT 'draft' CHECK (status IN ('draft','posted','reversed')),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, transaction_id),
    FOREIGN KEY (tenant_id, settlement_account_id) REFERENCES ledger_accounts(tenant_id,account_id),
    FOREIGN KEY (tenant_id, destination_account_id) REFERENCES ledger_accounts(tenant_id,account_id),
    CHECK ((transaction_type='TRANSFER' AND destination_account_id IS NOT NULL AND destination_account_id <> settlement_account_id)
        OR (transaction_type IN ('INCOME','EXPENSE') AND destination_account_id IS NULL))
);
CREATE INDEX ix_ledger_transactions_date ON ledger_transactions(tenant_id,transaction_date DESC,transaction_id);
CREATE TABLE ledger_transaction_allocations (
    tenant_id uuid NOT NULL,
    transaction_id uuid NOT NULL,
    account_id uuid NOT NULL,
    amount numeric(18,4) NOT NULL CHECK (amount > 0),
    PRIMARY KEY (tenant_id,transaction_id,account_id),
    FOREIGN KEY (tenant_id,transaction_id) REFERENCES ledger_transactions(tenant_id,transaction_id),
    FOREIGN KEY (tenant_id,account_id) REFERENCES ledger_accounts(tenant_id,account_id)
);
ALTER TABLE journal_entries ADD COLUMN transaction_id uuid NULL;
ALTER TABLE journal_entries ADD CONSTRAINT fk_journal_transaction
    FOREIGN KEY (tenant_id,transaction_id) REFERENCES ledger_transactions(tenant_id,transaction_id);
INSERT INTO journal_entry_kinds(code) VALUES ('transaction') ON CONFLICT DO NOTHING;
DO $$
DECLARE tbl text;
BEGIN
    FOREACH tbl IN ARRAY ARRAY['ledger_transactions','ledger_transaction_allocations'] LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',tbl);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',tbl);
        EXECUTE format('CREATE POLICY tenant_isolation ON %I USING (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid) WITH CHECK (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',tbl);
    END LOOP;
END $$;
