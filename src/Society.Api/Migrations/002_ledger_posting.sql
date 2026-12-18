CREATE TABLE fiscal_year_states (
    tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id),
    start_date date NOT NULL,
    is_closed boolean NOT NULL,
    PRIMARY KEY (tenant_id,start_date)
);
ALTER TABLE fiscal_year_states ENABLE ROW LEVEL SECURITY;
ALTER TABLE fiscal_year_states FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON fiscal_year_states
    USING (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid)
    WITH CHECK (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
ALTER TABLE journal_entries ADD COLUMN reverses_journal_id uuid NULL;
ALTER TABLE journal_entries ADD CONSTRAINT fk_reversed_journal
    FOREIGN KEY (tenant_id,reverses_journal_id) REFERENCES journal_entries(tenant_id,journal_id);
ALTER TABLE journal_entries ADD CONSTRAINT ck_journal_transaction_link CHECK
    ((entry_kind='opening' AND transaction_id IS NULL AND reverses_journal_id IS NULL)
      OR (entry_kind='transaction' AND transaction_id IS NOT NULL AND reverses_journal_id IS NULL)
      OR (entry_kind='reversal' AND transaction_id IS NOT NULL AND reverses_journal_id IS NOT NULL));
INSERT INTO journal_entry_kinds(code) VALUES ('reversal') ON CONFLICT DO NOTHING;
CREATE UNIQUE INDEX ux_transaction_journal ON journal_entries(tenant_id,transaction_id) WHERE entry_kind='transaction';
CREATE UNIQUE INDEX ux_journal_reversal ON journal_entries(tenant_id,reverses_journal_id) WHERE reverses_journal_id IS NOT NULL;

CREATE FUNCTION reject_journal_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Posted journals and lines are immutable' USING ERRCODE='23514';
END $$;
CREATE TRIGGER immutable_journal BEFORE UPDATE OR DELETE ON journal_entries
    FOR EACH ROW EXECUTE FUNCTION reject_journal_mutation();
CREATE TRIGGER immutable_journal_line BEFORE UPDATE OR DELETE ON journal_lines
    FOR EACH ROW EXECUTE FUNCTION reject_journal_mutation();
CREATE FUNCTION require_new_journal_for_line() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM journal_entries WHERE tenant_id=NEW.tenant_id AND journal_id=NEW.journal_id
        AND xmin::text::numeric = mod(pg_current_xact_id()::text::numeric,4294967296)) THEN
        RAISE EXCEPTION 'Lines may only be added with their new journal' USING ERRCODE='23514';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER new_journal_lines BEFORE INSERT ON journal_lines
    FOR EACH ROW EXECUTE FUNCTION require_new_journal_for_line();

-- Deferred until commit so all lines can be inserted in the same transaction.
CREATE FUNCTION check_transaction_journal_balance() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE d numeric; c numeric; n integer;
BEGIN
    IF NEW.entry_kind IN ('transaction','reversal') THEN
        SELECT coalesce(sum(debit),0),coalesce(sum(credit),0),count(*) INTO d,c,n
        FROM journal_lines WHERE tenant_id=NEW.tenant_id AND journal_id=NEW.journal_id;
        IF n<2 OR d<=0 OR d<>c THEN
            RAISE EXCEPTION 'Journal must balance' USING ERRCODE='23514';
        END IF;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER balanced_transaction_journal AFTER INSERT ON journal_entries
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION check_transaction_journal_balance();
