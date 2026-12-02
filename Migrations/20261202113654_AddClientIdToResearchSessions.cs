using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace myFirstDotnetProject.Migrations
{
    /// <inheritdoc />
    public partial class AddClientIdToResearchSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 清除 Phase 1-6 測試階段無匿名識別碼的既有紀錄（級聯刪除對應 research_sources）
            migrationBuilder.Sql("DELETE FROM research_sessions;");

            migrationBuilder.AddColumn<string>(
                name: "client_id",
                table: "research_sessions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "ix_research_sessions_client_id_created_at",
                table: "research_sessions",
                columns: new[] { "client_id", "created_at" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_research_sessions_client_id_created_at",
                table: "research_sessions");

            migrationBuilder.DropColumn(
                name: "client_id",
                table: "research_sessions");
        }
    }
}
