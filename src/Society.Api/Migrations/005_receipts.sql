CREATE TABLE receipt_documents (
 tenant_id uuid NOT NULL REFERENCES accounting_tenants(tenant_id), receipt_id uuid NOT NULL,
 uploader text NOT NULL, file_name varchar(255) NOT NULL, content_type text NOT NULL, content bytea NOT NULL,
 status text NOT NULL, fields jsonb, error text, draft_id uuid, created_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,receipt_id),
 FOREIGN KEY(tenant_id,draft_id) REFERENCES ledger_transactions(tenant_id,transaction_id)
);
CREATE TABLE receipt_outbox (
 tenant_id uuid NOT NULL, message_id uuid NOT NULL, receipt_id uuid NOT NULL, published_at timestamptz,
 PRIMARY KEY(tenant_id,message_id), FOREIGN KEY(tenant_id,receipt_id) REFERENCES receipt_documents(tenant_id,receipt_id)
);
CREATE TABLE receipt_inbox (
 tenant_id uuid NOT NULL, message_id uuid NOT NULL, PRIMARY KEY(tenant_id,message_id)
);
DO $$ DECLARE t text; BEGIN
 FOREACH t IN ARRAY ARRAY['receipt_documents','receipt_inbox'] LOOP
  EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY tenant_isolation ON %I USING (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid) WITH CHECK (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',t);
 END LOOP;
END $$;
-- Outbox contains only opaque routing identifiers. The publisher must scan
-- across tenants, while inserts remain tenant-scoped.
ALTER TABLE receipt_outbox ENABLE ROW LEVEL SECURITY;
ALTER TABLE receipt_outbox FORCE ROW LEVEL SECURITY;
CREATE POLICY receipt_outbox_read ON receipt_outbox FOR SELECT USING (true);
CREATE POLICY receipt_outbox_publish ON receipt_outbox FOR UPDATE USING (true) WITH CHECK (true);
CREATE POLICY receipt_outbox_insert ON receipt_outbox FOR INSERT
 WITH CHECK (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
