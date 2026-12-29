-- Apply once with both application processes stopped. Upgrade from the beta.1 schema.
BEGIN;
LOCK TABLE document_transfers, blockchain_blocks IN ACCESS EXCLUSIVE MODE;
CREATE TABLE IF NOT EXISTS transfer_audit (
    id integer PRIMARY KEY,
    sender_id integer NOT NULL,
    receiver_id integer NOT NULL,
    original_file_name varchar(255) NOT NULL
);
INSERT INTO transfer_audit(id,sender_id,receiver_id,original_file_name)
SELECT id,sender_id,receiver_id,original_file_name FROM document_transfers
ON CONFLICT (id) DO NOTHING;
DO $$
DECLARE old_fk text;
BEGIN
    IF EXISTS (SELECT 1 FROM transfer_audit a JOIN document_transfers t USING(id)
        WHERE (a.sender_id,a.receiver_id,a.original_file_name) IS DISTINCT FROM
              (t.sender_id,t.receiver_id,t.original_file_name)) THEN
        RAISE EXCEPTION 'Conflicting transfer audit identities';
    END IF;
    SELECT conname INTO old_fk FROM pg_constraint
    WHERE conrelid='blockchain_blocks'::regclass AND confrelid='document_transfers'::regclass
        AND contype='f' AND conkey=ARRAY[(SELECT attnum FROM pg_attribute
            WHERE attrelid='blockchain_blocks'::regclass AND attname='transfer_id')];
    IF old_fk IS NOT NULL THEN
        EXECUTE format('ALTER TABLE blockchain_blocks DROP CONSTRAINT %I', old_fk);
    END IF;
    IF NOT EXISTS (SELECT FROM pg_constraint WHERE conrelid='blockchain_blocks'::regclass
        AND confrelid='transfer_audit'::regclass AND contype='f') THEN
        ALTER TABLE blockchain_blocks ADD CONSTRAINT fk_audit_transfer
            FOREIGN KEY(transfer_id) REFERENCES transfer_audit(id) ON DELETE RESTRICT;
    END IF;
END $$;
CREATE TABLE IF NOT EXISTS file_deletions (
    stored_file_name varchar(255) PRIMARY KEY,
    queued_at timestamptz NOT NULL DEFAULT now()
);
COMMIT;
