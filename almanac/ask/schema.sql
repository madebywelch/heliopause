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
