using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Nurses.Api.Persistence.Migrations;

[DbContext(typeof(NurseProfileDbContext))]
[Migration("202611290001_ProfilesAndBookings")]
public sealed class ProfilesAndBookings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS nurse_profiles (
                nurse_id varchar(160) PRIMARY KEY,
                full_name varchar(200) NOT NULL DEFAULT '',
                cadre varchar(200) NOT NULL DEFAULT '',
                credential_number varchar(160) NOT NULL DEFAULT '',
                phone varchar(40) NOT NULL DEFAULT '',
                verification_status integer NOT NULL DEFAULT 0 CHECK (verification_status IN (0, 1, 2)),
                is_available boolean NOT NULL DEFAULT false,
                required_specialties text[] NOT NULL DEFAULT ARRAY[]::text[],
                average_rating double precision NOT NULL DEFAULT 0 CHECK (average_rating BETWEEN 0 AND 5),
                rating_count bigint NOT NULL DEFAULT 0 CHECK (rating_count >= 0),
                updated_at timestamptz NOT NULL DEFAULT now()
            );
            CREATE TABLE IF NOT EXISTS bookings (
                booking_id uuid PRIMARY KEY,
                nurse_id varchar(160) REFERENCES nurse_profiles(nurse_id) ON DELETE RESTRICT,
                status integer NOT NULL DEFAULT 0 CHECK (status IN (0, 1, 2, 3)),
                rating_stars integer CHECK (rating_stars IS NULL OR rating_stars BETWEEN 1 AND 5),
                review_text varchar(2000),
                rating_token_hash varchar(64),
                nurse_rating_stars integer CHECK (nurse_rating_stars IS NULL OR nurse_rating_stars BETWEEN 1 AND 5),
                nurse_review_text varchar(2000),
                created_at timestamptz NOT NULL DEFAULT now(),
                completed_at timestamptz
            );
            CREATE INDEX IF NOT EXISTS ix_bookings_nurse_id ON bookings(nurse_id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE IF EXISTS bookings; DROP TABLE IF EXISTS nurse_profiles;");
    }
}
