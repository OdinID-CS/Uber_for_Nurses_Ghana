CREATE EXTENSION IF NOT EXISTS postgis;

CREATE TABLE IF NOT EXISTS nurse_locations
(
    nurse_id text PRIMARY KEY,
    location geography(Point, 4326) NOT NULL,
    required_specialties text[] NOT NULL DEFAULT ARRAY[]::text[],
    is_available boolean NOT NULL DEFAULT false,
    updated_at timestamptz NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_nurse_locations_location_gist
    ON nurse_locations USING GIST (location);

CREATE INDEX IF NOT EXISTS ix_nurse_locations_specialties_gin
    ON nurse_locations USING GIN (required_specialties);
