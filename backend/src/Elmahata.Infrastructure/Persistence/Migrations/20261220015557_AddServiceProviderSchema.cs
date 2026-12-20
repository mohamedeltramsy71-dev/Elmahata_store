using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceProviderSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ServiceProviders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    NormalizedName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    DisabledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DisabledById = table.Column<int>(type: "int", nullable: true),
                    DisableReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceProviders", x => x.Id);
                    table.UniqueConstraint("AK_ServiceProviders_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_ServiceProviders_Disable", "([DisabledAtUtc] IS NULL AND [DisabledById] IS NULL AND [DisableReason] IS NULL)\nOR ([DisabledAtUtc] IS NOT NULL AND [DisabledById] IS NOT NULL\n    AND [DisableReason] IS NOT NULL AND LEN(TRIM([DisableReason])) > 0)");
                    table.CheckConstraint("CK_ServiceProviders_Name", "LEN(TRIM([Name])) > 0 AND LEN(TRIM([NormalizedName])) > 0");
                    table.ForeignKey(
                        name: "FK_ServiceProviders_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceProviders_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceProviders_Users_DisabledById",
                        column: x => x.DisabledById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceMachines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ProviderId = table.Column<long>(type: "bigint", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    NormalizedCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    InitialBalance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    RetiredOn = table.Column<DateOnly>(type: "date", nullable: true),
                    RetiredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RetiredById = table.Column<int>(type: "int", nullable: true),
                    RetireReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    LastActivityAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceMachines", x => x.Id);
                    table.UniqueConstraint("AK_ServiceMachines_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_ServiceMachines_Identity", "LEN(TRIM([Code])) > 0 AND LEN(TRIM([NormalizedCode])) > 0 AND LEN(TRIM([DisplayName])) > 0");
                    table.CheckConstraint("CK_ServiceMachines_InitialBalance", "[InitialBalance] >= 0");
                    table.CheckConstraint("CK_ServiceMachines_Retirement", "([RetiredOn] IS NULL AND [RetiredAtUtc] IS NULL AND [RetiredById] IS NULL AND [RetireReason] IS NULL)\nOR ([RetiredOn] IS NOT NULL AND [RetiredOn] >= [StartDate] AND [RetiredAtUtc] IS NOT NULL\n    AND [RetiredById] IS NOT NULL AND [RetireReason] IS NOT NULL AND LEN(TRIM([RetireReason])) > 0)");
                    table.ForeignKey(
                        name: "FK_ServiceMachines_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceMachines_ServiceProviders_BranchId_ProviderId",
                        columns: x => new { x.BranchId, x.ProviderId },
                        principalTable: "ServiceProviders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceMachines_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceMachines_Users_RetiredById",
                        column: x => x.RetiredById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceOperations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    MachineId = table.Column<long>(type: "bigint", nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<byte>(type: "tinyint", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ProviderNameSnapshot = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    MachineNameSnapshot = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceOperations", x => x.Id);
                    table.UniqueConstraint("AK_ServiceOperations_BranchId_MachineId_Id", x => new { x.BranchId, x.MachineId, x.Id });
                    table.CheckConstraint("CK_ServiceOperations_Request", "[OperationId] <> '00000000-0000-0000-0000-000000000000'\nAND ([Kind] IN (1, 3) OR ([Kind] IN (2, 4) AND [Reason] IS NOT NULL AND LEN(TRIM([Reason])) > 0))");
                    table.ForeignKey(
                        name: "FK_ServiceOperations_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceOperations_ServiceMachines_BranchId_MachineId",
                        columns: x => new { x.BranchId, x.MachineId },
                        principalTable: "ServiceMachines",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceOperations_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceDayClosures",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    MachineId = table.Column<long>(type: "bigint", nullable: false),
                    OperationRowId = table.Column<long>(type: "bigint", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    SupersedesId = table.Column<long>(type: "bigint", nullable: true),
                    OpeningBalance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NetTopUps = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ClosingBalance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ConsumedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, computedColumnSql: "CONVERT(decimal(18,2), [OpeningBalance] + [NetTopUps] - [ClosingBalance])", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceDayClosures", x => x.Id);
                    table.UniqueConstraint("AK_ServiceDayClosures_BranchId_MachineId_BusinessDate_Id", x => new { x.BranchId, x.MachineId, x.BusinessDate, x.Id });
                    table.CheckConstraint("CK_ServiceDayClosures_Balances", "[OpeningBalance] >= 0 AND [NetTopUps] >= 0 AND [ClosingBalance] >= 0\nAND [ClosingBalance] <= [OpeningBalance] + [NetTopUps]");
                    table.CheckConstraint("CK_ServiceDayClosures_Revision", "([Revision] = 1 AND [SupersedesId] IS NULL)\nOR ([Revision] > 1 AND [SupersedesId] IS NOT NULL AND [SupersedesId] <> [Id])");
                    table.ForeignKey(
                        name: "FK_ServiceDayClosures_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceDayClosures_ServiceDayClosures_BranchId_MachineId_BusinessDate_SupersedesId",
                        columns: x => new { x.BranchId, x.MachineId, x.BusinessDate, x.SupersedesId },
                        principalTable: "ServiceDayClosures",
                        principalColumns: new[] { "BranchId", "MachineId", "BusinessDate", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceDayClosures_ServiceOperations_BranchId_MachineId_OperationRowId",
                        columns: x => new { x.BranchId, x.MachineId, x.OperationRowId },
                        principalTable: "ServiceOperations",
                        principalColumns: new[] { "BranchId", "MachineId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceTopUps",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    MachineId = table.Column<long>(type: "bigint", nullable: false),
                    OperationRowId = table.Column<long>(type: "bigint", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LineNo = table.Column<byte>(type: "tinyint", nullable: false),
                    SignedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ReversalOfId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceTopUps", x => x.Id);
                    table.UniqueConstraint("AK_ServiceTopUps_BranchId_MachineId_BusinessDate_Id", x => new { x.BranchId, x.MachineId, x.BusinessDate, x.Id });
                    table.CheckConstraint("CK_ServiceTopUps_Amount", "[LineNo] >= 1 AND (([SignedAmount] > 0 AND [ReversalOfId] IS NULL)\nOR ([SignedAmount] < 0 AND [ReversalOfId] IS NOT NULL AND [ReversalOfId] <> [Id]))");
                    table.ForeignKey(
                        name: "FK_ServiceTopUps_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceTopUps_ServiceOperations_BranchId_MachineId_OperationRowId",
                        columns: x => new { x.BranchId, x.MachineId, x.OperationRowId },
                        principalTable: "ServiceOperations",
                        principalColumns: new[] { "BranchId", "MachineId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceTopUps_ServiceTopUps_BranchId_MachineId_BusinessDate_ReversalOfId",
                        columns: x => new { x.BranchId, x.MachineId, x.BusinessDate, x.ReversalOfId },
                        principalTable: "ServiceTopUps",
                        principalColumns: new[] { "BranchId", "MachineId", "BusinessDate", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceDayClosures_BranchId_BusinessDate_MachineId_Revision",
                table: "ServiceDayClosures",
                columns: new[] { "BranchId", "BusinessDate", "MachineId", "Revision" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceDayClosures_BranchId_MachineId_BusinessDate_Revision",
                table: "ServiceDayClosures",
                columns: new[] { "BranchId", "MachineId", "BusinessDate", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceDayClosures_BranchId_MachineId_BusinessDate_SupersedesId",
                table: "ServiceDayClosures",
                columns: new[] { "BranchId", "MachineId", "BusinessDate", "SupersedesId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceDayClosures_BranchId_MachineId_OperationRowId",
                table: "ServiceDayClosures",
                columns: new[] { "BranchId", "MachineId", "OperationRowId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceDayClosures_OperationRowId_BusinessDate",
                table: "ServiceDayClosures",
                columns: new[] { "OperationRowId", "BusinessDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceDayClosures_SupersedesId",
                table: "ServiceDayClosures",
                column: "SupersedesId",
                unique: true,
                filter: "[SupersedesId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceMachines_BranchId_NormalizedCode",
                table: "ServiceMachines",
                columns: new[] { "BranchId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceMachines_BranchId_ProviderId_RetiredOn_Id",
                table: "ServiceMachines",
                columns: new[] { "BranchId", "ProviderId", "RetiredOn", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceMachines_CreatedById",
                table: "ServiceMachines",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceMachines_RetiredById",
                table: "ServiceMachines",
                column: "RetiredById");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceOperations_ActorId",
                table: "ServiceOperations",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceOperations_BranchId_MachineId_BusinessDate_Id",
                table: "ServiceOperations",
                columns: new[] { "BranchId", "MachineId", "BusinessDate", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceOperations_BranchId_OperationId",
                table: "ServiceOperations",
                columns: new[] { "BranchId", "OperationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceProviders_BranchId_NormalizedName",
                table: "ServiceProviders",
                columns: new[] { "BranchId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceProviders_CreatedById",
                table: "ServiceProviders",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceProviders_DisabledById",
                table: "ServiceProviders",
                column: "DisabledById");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceTopUps_BranchId_MachineId_BusinessDate_ReversalOfId",
                table: "ServiceTopUps",
                columns: new[] { "BranchId", "MachineId", "BusinessDate", "ReversalOfId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceTopUps_BranchId_MachineId_OperationRowId",
                table: "ServiceTopUps",
                columns: new[] { "BranchId", "MachineId", "OperationRowId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceTopUps_OperationRowId_LineNo",
                table: "ServiceTopUps",
                columns: new[] { "OperationRowId", "LineNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceTopUps_ReversalOfId",
                table: "ServiceTopUps",
                column: "ReversalOfId",
                unique: true,
                filter: "[ReversalOfId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServiceDayClosures");

            migrationBuilder.DropTable(
                name: "ServiceTopUps");

            migrationBuilder.DropTable(
                name: "ServiceOperations");

            migrationBuilder.DropTable(
                name: "ServiceMachines");

            migrationBuilder.DropTable(
                name: "ServiceProviders");
        }
    }
}
