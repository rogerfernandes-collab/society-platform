CREATE TABLE import_batches (
 tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id), batch_id uuid NOT NULL,
 file_name varchar(255) NOT NULL, content_type text NOT NULL, content bytea NOT NULL,
 status text NOT NULL DEFAULT 'Staged', error text, declared_totals jsonb, computed_totals jsonb,
 created_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,batch_id)
);
CREATE TABLE import_rows (
 tenant_id uuid NOT NULL, batch_id uuid NOT NULL, row_number integer NOT NULL,
 input jsonb, source_cells jsonb, status text NOT NULL, error text, transaction_id uuid,
 PRIMARY KEY(tenant_id,batch_id,row_number),
 FOREIGN KEY(tenant_id,batch_id) REFERENCES import_batches(tenant_id,batch_id),
 FOREIGN KEY(tenant_id,transaction_id) REFERENCES ledger_transactions(tenant_id,transaction_id)
);
CREATE TABLE import_outbox (
 tenant_id uuid NOT NULL, message_id uuid NOT NULL, batch_id uuid NOT NULL,
 published_at timestamptz, PRIMARY KEY(tenant_id,message_id),
 FOREIGN KEY(tenant_id,batch_id) REFERENCES import_batches(tenant_id,batch_id)
);
CREATE TABLE import_inbox (
 tenant_id uuid NOT NULL, message_id uuid NOT NULL, processed_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,message_id)
);
DO $$ DECLARE t text; BEGIN
 -- Outbox contains routing identifiers only and is read by the publisher.
 FOREACH t IN ARRAY ARRAY['import_batches','import_rows','import_inbox'] LOOP
  EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY tenant_isolation ON %I USING (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid) WITH CHECK (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',t);
 END LOOP;
END $$;
