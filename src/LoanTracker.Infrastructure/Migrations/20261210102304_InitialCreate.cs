using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LoanTracker.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateTable(
                name: "lenders",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lenders", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "import_batches",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    lender_id = table.Column<int>(type: "integer", nullable: false),
                    file_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    format = table.Column<int>(type: "integer", nullable: false),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    total_rows = table.Column<int>(type: "integer", nullable: false),
                    accepted_rows = table.Column<int>(type: "integer", nullable: false),
                    rejected_rows = table.Column<int>(type: "integer", nullable: false),
                    inserted_loans = table.Column<int>(type: "integer", nullable: false),
                    updated_loans = table.Column<int>(type: "integer", nullable: false),
                    duration_ms = table.Column<long>(type: "bigint", nullable: false),
                    failure_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    duplicate_of_batch_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_batches", x => x.id);
                    table.ForeignKey(
                        name: "fk_import_batches_import_batches_duplicate_of_batch_id",
                        column: x => x.duplicate_of_batch_id,
                        principalTable: "import_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_import_batches_lenders_lender_id",
                        column: x => x.lender_id,
                        principalTable: "lenders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_errors",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    import_batch_id = table.Column<long>(type: "bigint", nullable: false),
                    row_number = table.Column<int>(type: "integer", nullable: false),
                    loan_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    field = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    raw_value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_errors", x => x.id);
                    table.ForeignKey(
                        name: "fk_import_errors_import_batches_import_batch_id",
                        column: x => x.import_batch_id,
                        principalTable: "import_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "loans",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    lender_id = table.Column<int>(type: "integer", nullable: false),
                    loan_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    borrower_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    property_street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    property_city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    property_state = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    property_zip = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    loan_type = table.Column<int>(type: "integer", nullable: false),
                    original_balance = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    principal_balance = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    origination_date = table.Column<DateOnly>(type: "date", nullable: false),
                    maturity_date = table.Column<DateOnly>(type: "date", nullable: false),
                    flood_zone = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    coverage_status = table.Column<int>(type: "integer", nullable: false),
                    lpi_stage = table.Column<int>(type: "integer", nullable: false),
                    coverage_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    coverage_evaluated_on = table.Column<DateOnly>(type: "date", nullable: false),
                    coverage_ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                    lapsed_since = table.Column<DateOnly>(type: "date", nullable: true),
                    last_import_batch_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_loans", x => x.id);
                    table.ForeignKey(
                        name: "fk_loans_import_batches_last_import_batch_id",
                        column: x => x.last_import_batch_id,
                        principalTable: "import_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_loans_lenders_lender_id",
                        column: x => x.lender_id,
                        principalTable: "lenders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "insurance_policies",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    loan_id = table.Column<long>(type: "bigint", nullable: false),
                    coverage_type = table.Column<int>(type: "integer", nullable: false),
                    carrier = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    policy_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    coverage_amount = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    effective_date = table.Column<DateOnly>(type: "date", nullable: false),
                    expiration_date = table.Column<DateOnly>(type: "date", nullable: false),
                    cancellation_date = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_insurance_policies", x => x.id);
                    table.ForeignKey(
                        name: "fk_insurance_policies_loans_loan_id",
                        column: x => x.loan_id,
                        principalTable: "loans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_import_batches_duplicate_of_batch_id",
                table: "import_batches",
                column: "duplicate_of_batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_import_batches_lender_id",
                table: "import_batches",
                column: "lender_id");

            migrationBuilder.CreateIndex(
                name: "ix_import_batches_received_at",
                table: "import_batches",
                column: "received_at");

            migrationBuilder.CreateIndex(
                name: "ix_import_batches_sha256",
                table: "import_batches",
                column: "sha256");

            migrationBuilder.CreateIndex(
                name: "ix_import_errors_import_batch_id_code",
                table: "import_errors",
                columns: new[] { "import_batch_id", "code" });

            migrationBuilder.CreateIndex(
                name: "ix_import_errors_import_batch_id_row_number",
                table: "import_errors",
                columns: new[] { "import_batch_id", "row_number" });

            migrationBuilder.CreateIndex(
                name: "ix_insurance_policies_loan_id",
                table: "insurance_policies",
                column: "loan_id");

            migrationBuilder.CreateIndex(
                name: "ix_lenders_code",
                table: "lenders",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loans_borrower_name_trgm",
                table: "loans",
                column: "borrower_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_loans_coverage_ends_on",
                table: "loans",
                column: "coverage_ends_on");

            migrationBuilder.CreateIndex(
                name: "ix_loans_coverage_status",
                table: "loans",
                column: "coverage_status");

            migrationBuilder.CreateIndex(
                name: "ix_loans_lapsed_since",
                table: "loans",
                column: "lapsed_since");

            migrationBuilder.CreateIndex(
                name: "ix_loans_last_import_batch_id",
                table: "loans",
                column: "last_import_batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_loans_lender_id_coverage_status",
                table: "loans",
                columns: new[] { "lender_id", "coverage_status" });

            migrationBuilder.CreateIndex(
                name: "ix_loans_lender_id_loan_number",
                table: "loans",
                columns: new[] { "lender_id", "loan_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loans_loan_number_trgm",
                table: "loans",
                column: "loan_number")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_loans_lpi_stage",
                table: "loans",
                column: "lpi_stage");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_errors");

            migrationBuilder.DropTable(
                name: "insurance_policies");

            migrationBuilder.DropTable(
                name: "loans");

            migrationBuilder.DropTable(
                name: "import_batches");

            migrationBuilder.DropTable(
                name: "lenders");
        }
    }
}
