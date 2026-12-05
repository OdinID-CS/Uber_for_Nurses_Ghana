BEGIN;

CREATE EXTENSION IF NOT EXISTS postgis;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_type AS type
        INNER JOIN pg_namespace AS schema ON schema.oid = type.typnamespace
        WHERE type.typname = 'verification_status'
          AND schema.nspname = 'public'
    ) THEN
        CREATE TYPE public.verification_status AS ENUM ('Pending', 'Approved', 'Rejected');
    END IF;
END
$$;

CREATE TABLE IF NOT EXISTS public.nurse_profiles
(
    nurse_id varchar(160) PRIMARY KEY,
    verification_status integer NOT NULL DEFAULT 0,
    is_available boolean NOT NULL DEFAULT false,
    required_specialties text[] NOT NULL DEFAULT ARRAY[]::text[],
    average_rating double precision NOT NULL DEFAULT 0,
    rating_count bigint NOT NULL DEFAULT 0,
    updated_at timestamptz NOT NULL DEFAULT now(),
    full_name varchar(200),
    status public.verification_status NOT NULL DEFAULT 'Pending',
    last_known_location geography(Point, 4326),
    CONSTRAINT ck_nurse_profiles_verification_status
        CHECK (verification_status IN (0, 1, 2)),
    CONSTRAINT ck_nurse_profiles_rating
        CHECK (average_rating BETWEEN 0 AND 5 AND rating_count >= 0)
);

ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS verification_status integer NOT NULL DEFAULT 0;
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS is_available boolean NOT NULL DEFAULT false;
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS required_specialties text[] NOT NULL DEFAULT ARRAY[]::text[];
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS average_rating double precision NOT NULL DEFAULT 0;
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS rating_count bigint NOT NULL DEFAULT 0;
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS updated_at timestamptz NOT NULL DEFAULT now();
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS full_name varchar(200);
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS cadre varchar(200) NOT NULL DEFAULT '';
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS credential_number varchar(160) NOT NULL DEFAULT '';
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS phone varchar(40) NOT NULL DEFAULT '';

UPDATE public.nurse_profiles
SET full_name = ''
WHERE full_name IS NULL;

ALTER TABLE public.nurse_profiles
    ALTER COLUMN full_name SET DEFAULT '';
ALTER TABLE public.nurse_profiles
    ALTER COLUMN full_name SET NOT NULL;

DO $$
DECLARE
    status_column_exists boolean;
BEGIN
    SELECT EXISTS (
        SELECT 1
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND table_name = 'nurse_profiles'
          AND column_name = 'status'
    )
    INTO status_column_exists;

    IF NOT status_column_exists THEN
        ALTER TABLE public.nurse_profiles
            ADD COLUMN status public.verification_status NOT NULL DEFAULT 'Pending';

        UPDATE public.nurse_profiles
        SET status = CASE verification_status
            WHEN 1 THEN 'Approved'::public.verification_status
            WHEN 2 THEN 'Rejected'::public.verification_status
            ELSE 'Pending'::public.verification_status
        END;
    END IF;
END
$$;

ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS status public.verification_status NOT NULL DEFAULT 'Pending';
ALTER TABLE public.nurse_profiles
    ADD COLUMN IF NOT EXISTS last_known_location geography(Point, 4326);

UPDATE public.nurse_profiles
SET status = CASE verification_status
    WHEN 1 THEN 'Approved'::public.verification_status
    WHEN 2 THEN 'Rejected'::public.verification_status
    ELSE 'Pending'::public.verification_status
END
WHERE status IS NULL
   OR verification_status IS DISTINCT FROM CASE status
       WHEN 'Approved' THEN 1
       WHEN 'Rejected' THEN 2
       ELSE 0
   END;

ALTER TABLE public.nurse_profiles
    ALTER COLUMN status SET DEFAULT 'Pending';
ALTER TABLE public.nurse_profiles
    ALTER COLUMN status SET NOT NULL;

CREATE OR REPLACE FUNCTION public.sync_nurse_profile_verification_status()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF COALESCE(NEW.verification_status, 0) <> 0 THEN
            NEW.status := CASE NEW.verification_status
                WHEN 1 THEN 'Approved'::public.verification_status
                WHEN 2 THEN 'Rejected'::public.verification_status
                ELSE 'Pending'::public.verification_status
            END;
        ELSE
            NEW.verification_status := CASE NEW.status
                WHEN 'Approved' THEN 1
                WHEN 'Rejected' THEN 2
                ELSE 0
            END;
        END IF;
    ELSIF NEW.verification_status IS DISTINCT FROM OLD.verification_status THEN
        NEW.status := CASE NEW.verification_status
            WHEN 1 THEN 'Approved'::public.verification_status
            WHEN 2 THEN 'Rejected'::public.verification_status
            ELSE 'Pending'::public.verification_status
        END;
    ELSIF NEW.status IS DISTINCT FROM OLD.status THEN
        NEW.verification_status := CASE NEW.status
            WHEN 'Approved' THEN 1
            WHEN 'Rejected' THEN 2
            ELSE 0
        END;
    END IF;

    RETURN NEW;
END
$$;

DROP TRIGGER IF EXISTS trg_nurse_profiles_sync_verification_status
    ON public.nurse_profiles;
CREATE TRIGGER trg_nurse_profiles_sync_verification_status
    BEFORE INSERT OR UPDATE OF verification_status, status
    ON public.nurse_profiles
    FOR EACH ROW
    EXECUTE FUNCTION public.sync_nurse_profile_verification_status();

CREATE INDEX IF NOT EXISTS ix_nurse_profiles_last_known_location_gist
    ON public.nurse_profiles
    USING GIST (last_known_location);
CREATE INDEX IF NOT EXISTS ix_nurse_profiles_availability_status
    ON public.nurse_profiles (is_available, status);

COMMIT;
