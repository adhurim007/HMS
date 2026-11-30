using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HrmsH.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PatientHospitalScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Patients_MedicalRecordNumber",
                table: "Patients");

            migrationBuilder.AddColumn<int>(
                name: "HospitalId",
                table: "Patients",
                type: "int",
                nullable: true);

            // Backfill: a patient belongs to the hospital of the facility where they were seen
            // (most recent visit, then appointment, invoice, lab order).
            migrationBuilder.Sql(@"
UPDATE p SET p.HospitalId = src.HospitalId
FROM Patients p
CROSS APPLY (
    SELECT TOP 1 f.HospitalId
    FROM (
        SELECT v.FacilityId, v.VisitDate AS At FROM Visits v WHERE v.PatientId = p.Id AND v.FacilityId IS NOT NULL
        UNION ALL
        SELECT a.FacilityId, a.ScheduledStart FROM Appointments a WHERE a.PatientId = p.Id AND a.FacilityId IS NOT NULL
        UNION ALL
        SELECT i.FacilityId, i.InvoiceDate FROM Invoices i WHERE i.PatientId = p.Id AND i.FacilityId IS NOT NULL
        UNION ALL
        SELECT l.FacilityId, l.OrderedAt FROM LaboratoryOrders l WHERE l.PatientId = p.Id AND l.FacilityId IS NOT NULL
    ) seen
    JOIN Facilities f ON f.Id = seen.FacilityId
    ORDER BY seen.At DESC
) src
WHERE p.HospitalId IS NULL;");

            // Patients never seen at a facility: assign the only hospital when there is exactly one.
            migrationBuilder.Sql(@"
IF (SELECT COUNT(*) FROM Hospitals WHERE IsDeleted = 0) = 1
    UPDATE Patients SET HospitalId = (SELECT TOP 1 Id FROM Hospitals WHERE IsDeleted = 0)
    WHERE HospitalId IS NULL;");

            // Users: derive the hospital from their facility; single-hospital installs get that hospital.
            // Super admins stay unscoped.
            migrationBuilder.Sql(@"
UPDATE u SET u.HospitalId = f.HospitalId
FROM AspNetUsers u JOIN Facilities f ON f.Id = u.FacilityId
WHERE u.HospitalId IS NULL;

IF (SELECT COUNT(*) FROM Hospitals WHERE IsDeleted = 0) = 1
    UPDATE u SET u.HospitalId = (SELECT TOP 1 Id FROM Hospitals WHERE IsDeleted = 0)
    FROM AspNetUsers u
    WHERE u.HospitalId IS NULL
      AND NOT EXISTS (
          SELECT 1 FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id = ur.RoleId
          WHERE ur.UserId = u.Id AND r.NormalizedName = 'SUPERADMIN');");

            migrationBuilder.CreateIndex(
                name: "IX_Patients_HospitalId_MedicalRecordNumber",
                table: "Patients",
                columns: new[] { "HospitalId", "MedicalRecordNumber" },
                unique: true,
                filter: "[HospitalId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Patients_MedicalRecordNumber",
                table: "Patients",
                column: "MedicalRecordNumber");

            migrationBuilder.AddForeignKey(
                name: "FK_Patients_Hospitals_HospitalId",
                table: "Patients",
                column: "HospitalId",
                principalTable: "Hospitals",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Patients_Hospitals_HospitalId",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_HospitalId_MedicalRecordNumber",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_MedicalRecordNumber",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "HospitalId",
                table: "Patients");

            migrationBuilder.CreateIndex(
                name: "IX_Patients_MedicalRecordNumber",
                table: "Patients",
                column: "MedicalRecordNumber",
                unique: true);
        }
    }
}
