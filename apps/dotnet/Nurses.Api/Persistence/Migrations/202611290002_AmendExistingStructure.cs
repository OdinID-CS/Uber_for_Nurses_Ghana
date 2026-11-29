using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Nurses.Api.Persistence.Migrations;

[DbContext(typeof(NurseProfileDbContext))]
[Migration("202611290002_AmendExistingStructure")]
public sealed class AmendExistingStructure : Migration
{
    private const string SqlResourceName =
        "Nurses.Api.Persistence.Migrations.001_Amend_Existing_Structure.sql";

    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(ReadMigrationSql(), suppressTransaction: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException(
            "The expand migration is intentionally non-destructive and cannot be automatically reversed.");

    private static string ReadMigrationSql()
    {
        var assembly = typeof(AmendExistingStructure).Assembly;
        using var stream = assembly.GetManifestResourceStream(SqlResourceName)
            ?? throw new InvalidOperationException(
                $"The embedded migration resource '{SqlResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
