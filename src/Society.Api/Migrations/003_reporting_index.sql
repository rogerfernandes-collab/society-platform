-- Cover tenant/date reporting scans over immutable posted journals.
CREATE INDEX ix_journal_entries_tenant_date
    ON journal_entries (tenant_id, entry_date, journal_id) INCLUDE (entry_kind);
