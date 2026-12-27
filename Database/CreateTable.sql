
-- Enable foreign key constraints
PRAGMA foreign_keys = ON;

-- ==========================================
-- Users Table
-- ==========================================

CREATE TABLE IF NOT EXISTS Users (
    user_id INTEGER PRIMARY KEY AUTOINCREMENT,

    username TEXT NOT NULL COLLATE NOCASE UNIQUE
        CHECK (length(trim(username)) > 0),

    first_name TEXT NOT NULL
        CHECK (length(trim(first_name)) > 0),

    last_name TEXT NOT NULL
        CHECK (length(trim(last_name)) > 0),

    date_of_birth DATE NOT NULL,

    pin_hash TEXT NOT NULL
        CHECK (length(pin_hash) > 0),

    pin_salt TEXT NOT NULL
        CHECK (length(pin_salt) > 0),

    failed_attempts INTEGER NOT NULL DEFAULT 0
        CHECK (failed_attempts >= 0),

    locked_until DATETIME DEFAULT NULL
);

-- ==========================================
-- Payment Record Table
-- ==========================================

CREATE TABLE IF NOT EXISTS PaymentRecord (
    record_id INTEGER PRIMARY KEY AUTOINCREMENT,

    user_id INTEGER NOT NULL,

    received_date DATE NOT NULL,

    base_year INTEGER NOT NULL
        CHECK (base_year BETWEEN 1867 AND 2200),

    payment_type TEXT NOT NULL
        CHECK (payment_type IN ('Benefit', 'Refund', 'Unclassified')),

    payment_subtype TEXT NOT NULL
        CHECK (length(trim(payment_subtype)) > 0),

    description TEXT DEFAULT NULL,

    amount INTEGER NOT NULL,

    FOREIGN KEY (user_id)
        REFERENCES Users(user_id)
);

-- ==========================================
-- Database Indexes
-- ==========================================

CREATE INDEX IF NOT EXISTS idx_payment_user_date
ON PaymentRecord(user_id, received_date);

CREATE INDEX IF NOT EXISTS idx_payment_user_year
ON PaymentRecord(user_id, base_year);

CREATE INDEX IF NOT EXISTS idx_payment_user_classification
ON PaymentRecord(user_id, payment_type, payment_subtype);

-- Unclassified is a migration-only status. New or edited records must
-- have a real category and a non-empty subtype. These triggers also
-- enforce the same rules on databases upgraded from the older schema.
CREATE TRIGGER IF NOT EXISTS validate_payment_classification_insert
BEFORE INSERT ON PaymentRecord
WHEN NEW.payment_type IS NULL
    OR NEW.payment_type NOT IN ('Benefit', 'Refund')
    OR NEW.payment_subtype IS NULL
    OR length(trim(NEW.payment_subtype)) = 0
BEGIN
    SELECT RAISE(ABORT, 'Select Benefit or Refund and enter a subtype.');
END;

CREATE TRIGGER IF NOT EXISTS validate_payment_classification_update
BEFORE UPDATE ON PaymentRecord
WHEN NEW.payment_type IS NULL
    OR NEW.payment_type NOT IN ('Benefit', 'Refund')
    OR NEW.payment_subtype IS NULL
    OR length(trim(NEW.payment_subtype)) = 0
BEGIN
    SELECT RAISE(ABORT, 'Select Benefit or Refund and enter a subtype.');
END;
