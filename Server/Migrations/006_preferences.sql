BEGIN;
ALTER TABLE users
    ADD COLUMN IF NOT EXISTS language varchar(2) CHECK (language IN ('en','ru','he')),
    ADD COLUMN IF NOT EXISTS dark_theme boolean NOT NULL DEFAULT true;
COMMIT;
