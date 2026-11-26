using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChecklistStepTextDocument : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "text_document_id",
                schema: "project",
                table: "checklist_steps",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "text_document_id",
                schema: "project",
                table: "checklist_steps");
        }
    }
}
