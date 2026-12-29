CREATE TABLE IF NOT EXISTS ask_day (
  day TEXT PRIMARY KEY,
  calls INTEGER NOT NULL,
  nanos INTEGER NOT NULL,
  microneurons INTEGER NOT NULL,
  visitors TEXT NOT NULL,
  pending TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS ask_cache (
  day TEXT NOT NULL,
  digest TEXT NOT NULL,
  reply TEXT NOT NULL,
  PRIMARY KEY(day, digest)
);

-- Retain only spend and call totals after yesterday's leases expire.
CREATE TRIGGER IF NOT EXISTS ask_rollover AFTER INSERT ON ask_day BEGIN
  DELETE FROM ask_cache WHERE day < NEW.day;
  UPDATE ask_day SET visitors = '{}', pending = '{}'
    WHERE day < date(NEW.day, '-1 day') AND visitors <> '{}';
END;

-- Questions without an answer. Strangers wrote them: only Robert reads them, never an agent or a model.
-- Nothing here may tell who asked or at what time. Day and build are those of the first time.
CREATE TABLE IF NOT EXISTS ask_missing (
  question TEXT NOT NULL COLLATE NOCASE,
  source TEXT NOT NULL CHECK (source IN ('website', 'game')),
  day TEXT NOT NULL,
  build TEXT NOT NULL,
  times INTEGER NOT NULL,
  PRIMARY KEY(question, source)
) WITHOUT ROWID;
CREATE INDEX IF NOT EXISTS ask_missing_day ON ask_missing(day);

-- Also on days when every question has an answer.
CREATE TRIGGER IF NOT EXISTS ask_missing_expiry AFTER INSERT ON ask_day BEGIN
  DELETE FROM ask_missing WHERE day <= date(NEW.day, '-90 day');
END;
