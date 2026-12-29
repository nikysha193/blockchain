BEGIN;
CREATE TABLE IF NOT EXISTS user_sessions (
    user_id integer PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE,
    token_hash bytea UNIQUE NOT NULL CHECK (octet_length(token_hash) = 32),
    expires_at timestamptz NOT NULL
);
CREATE TABLE IF NOT EXISTS session_requests (
    token_hash bytea NOT NULL REFERENCES user_sessions(token_hash) ON DELETE CASCADE,
    request_id uuid NOT NULL,
    expires_at timestamptz NOT NULL,
    PRIMARY KEY (token_hash, request_id)
);
COMMIT;
