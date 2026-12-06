using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HrmsH.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LabCriticalValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CriticalHigh",
                table: "DiagnosticTests",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CriticalLow",
                table: "DiagnosticTests",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LabCriticalAlerts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    LaboratoryOrderId = table.Column<int>(type: "int", nullable: false),
                    LaboratoryResultId = table.Column<int>(type: "int", nullable: false),
                    DoctorId = table.Column<int>(type: "int", nullable: true),
                    TestName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    ReferenceRange = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RaisedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AcknowledgedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AcknowledgedByUserId = table.Column<int>(type: "int", nullable: true),
                    AcknowledgedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Channel = table.Column<int>(type: "int", nullable: true),
                    CommunicatedTo = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabCriticalAlerts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LabCriticalAlerts_LaboratoryOrders_LaboratoryOrderId",
                        column: x => x.LaboratoryOrderId,
                        principalTable: "LaboratoryOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LabCriticalAlerts_LaboratoryResults_LaboratoryResultId",
                        column: x => x.LaboratoryResultId,
                        principalTable: "LaboratoryResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LabCriticalAlerts_Patients_PatientId",
                        column: x => x.PatientId,
                        principalTable: "Patients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LabCriticalAlerts_StaffMembers_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LabCriticalAlerts_AcknowledgedAt_RaisedAt",
                table: "LabCriticalAlerts",
                columns: new[] { "AcknowledgedAt", "RaisedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LabCriticalAlerts_DoctorId_AcknowledgedAt",
                table: "LabCriticalAlerts",
                columns: new[] { "DoctorId", "AcknowledgedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LabCriticalAlerts_LaboratoryOrderId",
                table: "LabCriticalAlerts",
                column: "LaboratoryOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_LabCriticalAlerts_LaboratoryResultId",
                table: "LabCriticalAlerts",
                column: "LaboratoryResultId");

            migrationBuilder.CreateIndex(
                name: "IX_LabCriticalAlerts_PatientId",
                table: "LabCriticalAlerts",
                column: "PatientId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LabCriticalAlerts");

            migrationBuilder.DropColumn(
                name: "CriticalHigh",
                table: "DiagnosticTests");

            migrationBuilder.DropColumn(
                name: "CriticalLow",
                table: "DiagnosticTests");
        }
    }
}
