using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HrmsH.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FacilityStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FacilityId",
                table: "StockBatches",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockBatches_FacilityId_ProductId",
                table: "StockBatches",
                columns: new[] { "FacilityId", "ProductId" });

            migrationBuilder.AddForeignKey(
                name: "FK_StockBatches_Facilities_FacilityId",
                table: "StockBatches",
                column: "FacilityId",
                principalTable: "Facilities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Existing stock: the facility of the batch's first movement that names one (purchases record it);
            // with a single hospital, everything left goes to its main facility. Anything else stays unassigned
            // (usable everywhere) until it is assigned from Pharmacy > Stock by facility.
            migrationBuilder.Sql(@"
UPDATE b SET FacilityId = m.FacilityId
FROM StockBatches b
CROSS APPLY (SELECT TOP 1 sm.FacilityId FROM StockMovements sm
             JOIN Facilities f ON f.Id = sm.FacilityId
             WHERE sm.StockBatchId = b.Id AND sm.FacilityId IS NOT NULL ORDER BY sm.Id) m
WHERE b.FacilityId IS NULL;

IF (SELECT COUNT(DISTINCT HospitalId) FROM Facilities WHERE IsDeleted = 0) = 1
    UPDATE StockBatches
    SET FacilityId = (SELECT TOP 1 Id FROM Facilities WHERE IsDeleted = 0 ORDER BY CASE WHEN ParentId IS NULL THEN 0 ELSE 1 END, Id)
    WHERE FacilityId IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockBatches_Facilities_FacilityId",
                table: "StockBatches");

            migrationBuilder.DropIndex(
                name: "IX_StockBatches_FacilityId_ProductId",
                table: "StockBatches");

            migrationBuilder.DropColumn(
                name: "FacilityId",
                table: "StockBatches");
        }
    }
}
