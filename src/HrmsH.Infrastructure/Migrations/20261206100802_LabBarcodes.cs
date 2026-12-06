using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HrmsH.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LabBarcodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ReceivedAt",
                table: "LaboratorySamples",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceivedByName",
                table: "LaboratorySamples",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RejectedAt",
                table: "LaboratorySamples",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "LaboratorySamples",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SampleType",
                table: "DiagnosticTests",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceivedAt",
                table: "LaboratorySamples");

            migrationBuilder.DropColumn(
                name: "ReceivedByName",
                table: "LaboratorySamples");

            migrationBuilder.DropColumn(
                name: "RejectedAt",
                table: "LaboratorySamples");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "LaboratorySamples");

            migrationBuilder.DropColumn(
                name: "SampleType",
                table: "DiagnosticTests");
        }
    }
}
