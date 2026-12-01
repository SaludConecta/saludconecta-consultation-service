using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SaludConecta.Consultation.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "assistant_usage",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    year_month = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_count = table.Column<int>(type: "integer", nullable: false),
                    estimated_cost_usd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assistant_usage", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "clinical_summary_views",
                columns: table => new
                {
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    coverage_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    last_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sources_json = table.Column<string>(type: "jsonb", nullable: false),
                    allergies_json = table.Column<string>(type: "jsonb", nullable: false),
                    conditions_json = table.Column<string>(type: "jsonb", nullable: false),
                    medications_json = table.Column<string>(type: "jsonb", nullable: false),
                    latest_observations_json = table.Column<string>(type: "jsonb", nullable: false),
                    allergies_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    conditions_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    medications_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    observations_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clinical_summary_views", x => x.patient_id);
                });

            migrationBuilder.CreateTable(
                name: "continuity_links",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    counter_reference_document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_continuity_links", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "document_views",
                columns: table => new
                {
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    content_available = table.Column<bool>(type: "boolean", nullable: false),
                    related_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin_establishment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin_establishment_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    destination_establishment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destination_establishment_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    reason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    source_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    establishment_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    establishment_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    author = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    validation_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    integrated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_document_views", x => x.document_id);
                });

            migrationBuilder.CreateTable(
                name: "glossary_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    term = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    normalized_term = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    definition = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    synonyms_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_glossary_entries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "history_entries",
                columns: table => new
                {
                    record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    establishment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    establishment_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    practitioner = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    source_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    author = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    validation_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    integrated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_history_entries", x => x.record_id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbox_messages", x => x.event_id);
                });

            migrationBuilder.CreateTable(
                name: "observation_points",
                columns: table => new
                {
                    record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    system = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    display = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    value = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    value_text = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    unit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reference_low = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    reference_high = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    interpretation = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    effective_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    establishment_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    establishment_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    author = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    validation_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    integrated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_observation_points", x => x.record_id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    routing_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    producer = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    payload_json = table.Column<string>(type: "jsonb", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    retry_count = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_assistant_usage_year_month_actor_id",
                table: "assistant_usage",
                columns: new[] { "year_month", "actor_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_continuity_links_patient_id_reference_document_id",
                table: "continuity_links",
                columns: new[] { "patient_id", "reference_document_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_document_views_patient_id_type_date",
                table: "document_views",
                columns: new[] { "patient_id", "type", "date" });

            migrationBuilder.CreateIndex(
                name: "IX_glossary_entries_normalized_term",
                table: "glossary_entries",
                column: "normalized_term",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_history_entries_patient_id_establishment_id",
                table: "history_entries",
                columns: new[] { "patient_id", "establishment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_history_entries_patient_id_occurred_at",
                table: "history_entries",
                columns: new[] { "patient_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_observation_points_patient_id_code_effective_at",
                table: "observation_points",
                columns: new[] { "patient_id", "code", "effective_at" });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_published_at",
                table: "outbox_messages",
                column: "published_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "assistant_usage");

            migrationBuilder.DropTable(
                name: "clinical_summary_views");

            migrationBuilder.DropTable(
                name: "continuity_links");

            migrationBuilder.DropTable(
                name: "document_views");

            migrationBuilder.DropTable(
                name: "glossary_entries");

            migrationBuilder.DropTable(
                name: "history_entries");

            migrationBuilder.DropTable(
                name: "inbox_messages");

            migrationBuilder.DropTable(
                name: "observation_points");

            migrationBuilder.DropTable(
                name: "outbox_messages");
        }
    }
}
