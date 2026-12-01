using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace myFirstDotnetProject.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "research_sessions",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    topic = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    current_stage = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    progress_percentage = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    report_markdown = table.Column<string>(type: "text", nullable: true),
                    error_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_research_sessions", x => x.id);
                    table.CheckConstraint("ck_research_sessions_progress_range", "progress_percentage >= 0 AND progress_percentage <= 100");
                });

            migrationBuilder.CreateTable(
                name: "research_sources",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    research_session_id = table.Column<int>(type: "integer", nullable: false),
                    source_type = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fetch_status = table.Column<int>(type: "integer", nullable: false),
                    credibility = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_duplicate = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    summary = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_research_sources", x => x.id);
                    table.ForeignKey(
                        name: "FK_research_sources_research_sessions_research_session_id",
                        column: x => x.research_session_id,
                        principalTable: "research_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_research_sessions_created_at",
                table: "research_sessions",
                column: "created_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_research_sources_research_session_id",
                table: "research_sources",
                column: "research_session_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "research_sources");

            migrationBuilder.DropTable(
                name: "research_sessions");
        }
    }
}
