-- Stop and resolve ambiguous existing identities before enabling the new policy.
BEGIN;
CREATE UNIQUE INDEX IF NOT EXISTS users_username_lower ON users(lower(username));
CREATE UNIQUE INDEX IF NOT EXISTS users_email_lower ON users(lower(email));
COMMIT;
