-- Baseline of the three original tables. A clean install never needs cascading ledger deletion.
BEGIN;
CREATE TABLE IF NOT EXISTS users (
    id serial PRIMARY KEY,
    username varchar(50) NOT NULL UNIQUE,
    email varchar(100) NOT NULL UNIQUE,
    password_hash text NOT NULL,
    created_at timestamp DEFAULT CURRENT_TIMESTAMP
);
CREATE TABLE IF NOT EXISTS document_transfers (
    id serial PRIMARY KEY,
    sender_id integer NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    receiver_id integer NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    original_file_name varchar(255) NOT NULL,
    stored_file_name varchar(255) NOT NULL UNIQUE,
    file_size bigint NOT NULL,
    document_hash text NOT NULL,
    encrypted_aes_key text NOT NULL,
    aes_nonce text NOT NULL,
    aes_tag text NOT NULL,
    status varchar(30) NOT NULL DEFAULT 'Sent',
    created_at timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT check_different_users CHECK (sender_id <> receiver_id)
);
CREATE TABLE IF NOT EXISTS blockchain_blocks (
    id serial PRIMARY KEY,
    transfer_id integer NOT NULL REFERENCES document_transfers(id) ON DELETE RESTRICT,
    document_hash text NOT NULL,
    action varchar(30) NOT NULL,
    previous_hash text,
    block_hash text NOT NULL UNIQUE,
    created_at timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_document_transfers_sender ON document_transfers(sender_id);
CREATE INDEX IF NOT EXISTS idx_document_transfers_receiver ON document_transfers(receiver_id);
CREATE INDEX IF NOT EXISTS idx_blockchain_transfer ON blockchain_blocks(transfer_id);
COMMIT;
