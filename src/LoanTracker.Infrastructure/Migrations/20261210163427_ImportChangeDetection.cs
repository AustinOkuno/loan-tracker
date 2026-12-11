using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoanTracker.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ImportChangeDetection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_loans_import_batches_last_import_batch_id",
                table: "loans");

            migrationBuilder.DropIndex(
                name: "ix_loans_last_import_batch_id",
                table: "loans");

            migrationBuilder.DropIndex(
                name: "ix_loans_loan_number_trgm",
                table: "loans");

            migrationBuilder.AddColumn<long>(
                name: "policy_set_hash",
                table: "loans",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "unchanged_loans",
                table: "import_batches",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Not in the EF model (EF cannot express an index on an expression); see LoanConfiguration.
            migrationBuilder.Sql("CREATE INDEX ix_loans_loan_number_upper ON loans (upper(loan_number) text_pattern_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX ix_loans_loan_number_upper;");

            migrationBuilder.DropColumn(
                name: "policy_set_hash",
                table: "loans");

            migrationBuilder.DropColumn(
                name: "unchanged_loans",
                table: "import_batches");

            migrationBuilder.CreateIndex(
                name: "ix_loans_last_import_batch_id",
                table: "loans",
                column: "last_import_batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_loans_loan_number_trgm",
                table: "loans",
                column: "loan_number")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.AddForeignKey(
                name: "fk_loans_import_batches_last_import_batch_id",
                table: "loans",
                column: "last_import_batch_id",
                principalTable: "import_batches",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
