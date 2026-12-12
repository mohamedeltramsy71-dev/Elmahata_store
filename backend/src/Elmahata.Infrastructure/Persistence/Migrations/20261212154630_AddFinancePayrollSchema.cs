using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancePayrollSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Employees",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Employees_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExpenseCategories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    NormalizedName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    SystemKind = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseCategories", x => x.Id);
                    table.UniqueConstraint("AK_ExpenseCategories_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_ExpenseCategories_Name", "LEN([Name]) > 0 AND LEN([NormalizedName]) > 0");
                    table.CheckConstraint("CK_ExpenseCategories_SystemKind", "[SystemKind] IS NULL OR ([SystemKind] IN (2, 3) AND [IsActive] = 1)");
                    table.ForeignKey(
                        name: "FK_ExpenseCategories_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceActivations",
                columns: table => new
                {
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActivatedById = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceActivations", x => x.BranchId);
                    table.CheckConstraint("CK_FinanceActivations_Reason", "LEN([Reason]) > 0");
                    table.ForeignKey(
                        name: "FK_FinanceActivations_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceActivations_Users_ActivatedById",
                        column: x => x.ActivatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MoneyAccounts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    TerminalId = table.Column<int>(type: "int", nullable: true),
                    PaymentMethodId = table.Column<int>(type: "int", nullable: true),
                    WalletKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Balance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MoneyAccounts", x => x.Id);
                    table.UniqueConstraint("AK_MoneyAccounts_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_MoneyAccounts_Balance", "[Balance] >= 0 AND ([IsActive] = 1 OR [Balance] = 0)");
                    table.CheckConstraint("CK_MoneyAccounts_Name", "LEN([Name]) > 0");
                    table.CheckConstraint("CK_MoneyAccounts_Shape", "([Kind] = 1 AND [TerminalId] IS NOT NULL AND [PaymentMethodId] IS NULL AND [WalletKey] IS NULL)\nOR ([Kind] = 2 AND [TerminalId] IS NULL AND [PaymentMethodId] IS NOT NULL AND [WalletKey] IS NOT NULL AND LEN([WalletKey]) > 0)");
                    table.ForeignKey(
                        name: "FK_MoneyAccounts_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyAccounts_PaymentMethods_PaymentMethodId",
                        column: x => x.PaymentMethodId,
                        principalTable: "PaymentMethods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyAccounts_Terminals_TerminalId",
                        column: x => x.TerminalId,
                        principalTable: "Terminals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MoneyTransactions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    CustomerPaymentId = table.Column<long>(type: "bigint", nullable: true),
                    SupplierPaymentId = table.Column<long>(type: "bigint", nullable: true),
                    SourceEvent = table.Column<int>(type: "int", nullable: true),
                    ReversalOfId = table.Column<long>(type: "bigint", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MoneyTransactions", x => x.Id);
                    table.UniqueConstraint("AK_MoneyTransactions_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_MoneyTransactions_Kind", "[Kind] BETWEEN 1 AND 12");
                    table.CheckConstraint("CK_MoneyTransactions_Number", "[Number] IS NULL OR LEN([Number]) > 0");
                    table.CheckConstraint("CK_MoneyTransactions_Reversal", "[ReversalOfId] IS NULL OR ([ReversalOfId] <> [Id] AND [Kind] IN (5, 6, 11))");
                    table.CheckConstraint("CK_MoneyTransactions_Source", "([Kind] = 5 AND [CustomerPaymentId] IS NOT NULL AND [SupplierPaymentId] IS NULL AND [SourceEvent] IS NULL)\nOR ([Kind] = 6 AND [CustomerPaymentId] IS NULL AND [SupplierPaymentId] IS NOT NULL AND [SourceEvent] IS NOT NULL AND [SourceEvent] IN (1, 2))\nOR ([Kind] NOT IN (5, 6) AND [CustomerPaymentId] IS NULL AND [SupplierPaymentId] IS NULL AND [SourceEvent] IS NULL)");
                    table.ForeignKey(
                        name: "FK_MoneyTransactions_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyTransactions_CustomerPayments_CustomerPaymentId",
                        column: x => x.CustomerPaymentId,
                        principalTable: "CustomerPayments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyTransactions_MoneyTransactions_BranchId_ReversalOfId",
                        columns: x => new { x.BranchId, x.ReversalOfId },
                        principalTable: "MoneyTransactions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyTransactions_SupplierPayments_SupplierPaymentId",
                        column: x => x.SupplierPaymentId,
                        principalTable: "SupplierPayments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyTransactions_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SalaryTerms",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    EffectiveMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    MonthlySalary = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PayDay = table.Column<int>(type: "int", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalaryTerms", x => x.Id);
                    table.UniqueConstraint("AK_SalaryTerms_BranchId_EmployeeId_Id", x => new { x.BranchId, x.EmployeeId, x.Id });
                    table.CheckConstraint("CK_SalaryTerms_Terms", "DAY([EffectiveMonth]) = 1 AND [MonthlySalary] > 0 AND [PayDay] BETWEEN 1 AND 31");
                    table.ForeignKey(
                        name: "FK_SalaryTerms_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SalaryTerms_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SalaryTerms_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeAdvances",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MoneyTransactionId = table.Column<long>(type: "bigint", nullable: false),
                    ApprovedById = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeAdvances", x => x.Id);
                    table.UniqueConstraint("AK_EmployeeAdvances_EmployeeId_Id", x => new { x.EmployeeId, x.Id });
                    table.CheckConstraint("CK_EmployeeAdvances_Amount", "[Amount] > 0 AND LEN([Reason]) > 0");
                    table.ForeignKey(
                        name: "FK_EmployeeAdvances_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeAdvances_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeAdvances_MoneyTransactions_BranchId_MoneyTransactionId",
                        columns: x => new { x.BranchId, x.MoneyTransactionId },
                        principalTable: "MoneyTransactions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeAdvances_Users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MoneyEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    TransactionId = table.Column<long>(type: "bigint", nullable: false),
                    LineNo = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<long>(type: "bigint", nullable: false),
                    ShiftId = table.Column<long>(type: "bigint", nullable: true),
                    Role = table.Column<int>(type: "int", nullable: false),
                    SignedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MoneyEntries", x => x.Id);
                    table.CheckConstraint("CK_MoneyEntries_Amount", "[SignedAmount] <> 0 AND [BalanceAfter] >= 0 AND [LineNo] > 0");
                    table.CheckConstraint("CK_MoneyEntries_Role", "([Role] IN (1, 4, 7) AND [SignedAmount] > 0)\nOR ([Role] IN (2, 3, 5) AND [SignedAmount] < 0) OR [Role] = 6");
                    table.ForeignKey(
                        name: "FK_MoneyEntries_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyEntries_MoneyAccounts_BranchId_AccountId",
                        columns: x => new { x.BranchId, x.AccountId },
                        principalTable: "MoneyAccounts",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyEntries_MoneyTransactions_BranchId_TransactionId",
                        columns: x => new { x.BranchId, x.TransactionId },
                        principalTable: "MoneyTransactions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyEntries_Shifts_ShiftId",
                        column: x => x.ShiftId,
                        principalTable: "Shifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PayrollRuns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    SalaryTermId = table.Column<long>(type: "bigint", nullable: false),
                    SalaryMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EmployeeNameSnapshot = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    GrossSalary = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AdvanceDeducted = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NetPayable = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Number = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ApprovedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ApprovedById = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollRuns", x => x.Id);
                    table.UniqueConstraint("AK_PayrollRuns_BranchId_EmployeeId_Id", x => new { x.BranchId, x.EmployeeId, x.Id });
                    table.UniqueConstraint("AK_PayrollRuns_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_PayrollRuns_Amounts", "[GrossSalary] > 0 AND [AdvanceDeducted] BETWEEN 0 AND [GrossSalary]\nAND [NetPayable] = [GrossSalary] - [AdvanceDeducted]");
                    table.CheckConstraint("CK_PayrollRuns_Month", "DAY([SalaryMonth]) = 1 AND [DueDate] BETWEEN [SalaryMonth] AND EOMONTH([SalaryMonth])");
                    table.CheckConstraint("CK_PayrollRuns_Number", "LEN([Number]) > 0");
                    table.ForeignKey(
                        name: "FK_PayrollRuns_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollRuns_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollRuns_SalaryTerms_BranchId_EmployeeId_SalaryTermId",
                        columns: x => new { x.BranchId, x.EmployeeId, x.SalaryTermId },
                        principalTable: "SalaryTerms",
                        principalColumns: new[] { "BranchId", "EmployeeId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollRuns_Users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AdvanceDeductions",
                columns: table => new
                {
                    PayrollRunId = table.Column<long>(type: "bigint", nullable: false),
                    AdvanceId = table.Column<long>(type: "bigint", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdvanceDeductions", x => new { x.PayrollRunId, x.AdvanceId });
                    table.CheckConstraint("CK_AdvanceDeductions_Amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_AdvanceDeductions_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdvanceDeductions_EmployeeAdvances_EmployeeId_AdvanceId",
                        columns: x => new { x.EmployeeId, x.AdvanceId },
                        principalTable: "EmployeeAdvances",
                        principalColumns: new[] { "EmployeeId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdvanceDeductions_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdvanceDeductions_PayrollRuns_BranchId_EmployeeId_PayrollRunId",
                        columns: x => new { x.BranchId, x.EmployeeId, x.PayrollRunId },
                        principalTable: "PayrollRuns",
                        principalColumns: new[] { "BranchId", "EmployeeId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Expenses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    CategoryId = table.Column<int>(type: "int", nullable: false),
                    CategoryNameSnapshot = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    ExpenseKind = table.Column<int>(type: "int", nullable: false),
                    SignedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RecognizedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    MoneyTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    PayrollRunId = table.Column<long>(type: "bigint", nullable: true),
                    ReversalOfExpenseId = table.Column<long>(type: "bigint", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expenses", x => x.Id);
                    table.UniqueConstraint("AK_Expenses_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_Expenses_Amount", "([ReversalOfExpenseId] IS NULL AND [SignedAmount] > 0)\nOR ([ReversalOfExpenseId] IS NOT NULL AND [ReversalOfExpenseId] <> [Id] AND [SignedAmount] < 0)");
                    table.CheckConstraint("CK_Expenses_Source", "([ExpenseKind] IN (1, 2) AND [MoneyTransactionId] IS NOT NULL AND [PayrollRunId] IS NULL)\nOR ([ExpenseKind] = 3 AND [MoneyTransactionId] IS NULL AND [PayrollRunId] IS NOT NULL AND [ReversalOfExpenseId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_Expenses_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expenses_ExpenseCategories_BranchId_CategoryId",
                        columns: x => new { x.BranchId, x.CategoryId },
                        principalTable: "ExpenseCategories",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expenses_Expenses_BranchId_ReversalOfExpenseId",
                        columns: x => new { x.BranchId, x.ReversalOfExpenseId },
                        principalTable: "Expenses",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expenses_MoneyTransactions_BranchId_MoneyTransactionId",
                        columns: x => new { x.BranchId, x.MoneyTransactionId },
                        principalTable: "MoneyTransactions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expenses_PayrollRuns_BranchId_PayrollRunId",
                        columns: x => new { x.BranchId, x.PayrollRunId },
                        principalTable: "PayrollRuns",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expenses_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PayrollPayments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    PayrollRunId = table.Column<long>(type: "bigint", nullable: false),
                    MoneyTransactionId = table.Column<long>(type: "bigint", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PaidById = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollPayments", x => x.Id);
                    table.CheckConstraint("CK_PayrollPayments_Amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_PayrollPayments_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollPayments_MoneyTransactions_BranchId_MoneyTransactionId",
                        columns: x => new { x.BranchId, x.MoneyTransactionId },
                        principalTable: "MoneyTransactions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollPayments_PayrollRuns_BranchId_PayrollRunId",
                        columns: x => new { x.BranchId, x.PayrollRunId },
                        principalTable: "PayrollRuns",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollPayments_Users_PaidById",
                        column: x => x.PaidById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdvanceDeductions_BranchId_EmployeeId_PayrollRunId",
                table: "AdvanceDeductions",
                columns: new[] { "BranchId", "EmployeeId", "PayrollRunId" });

            migrationBuilder.CreateIndex(
                name: "IX_AdvanceDeductions_EmployeeId_AdvanceId",
                table: "AdvanceDeductions",
                columns: new[] { "EmployeeId", "AdvanceId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAdvances_ApprovedById",
                table: "EmployeeAdvances",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAdvances_BranchId_MoneyTransactionId",
                table: "EmployeeAdvances",
                columns: new[] { "BranchId", "MoneyTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAdvances_EmployeeId_PaidAtUtc_Id",
                table: "EmployeeAdvances",
                columns: new[] { "EmployeeId", "PaidAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAdvances_MoneyTransactionId",
                table: "EmployeeAdvances",
                column: "MoneyTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employees_UserId",
                table: "Employees",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseCategories_BranchId_NormalizedName",
                table: "ExpenseCategories",
                columns: new[] { "BranchId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseCategories_BranchId_SystemKind",
                table: "ExpenseCategories",
                columns: new[] { "BranchId", "SystemKind" },
                unique: true,
                filter: "[SystemKind] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_BranchId_CategoryId",
                table: "Expenses",
                columns: new[] { "BranchId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_BranchId_MoneyTransactionId",
                table: "Expenses",
                columns: new[] { "BranchId", "MoneyTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_BranchId_PayrollRunId",
                table: "Expenses",
                columns: new[] { "BranchId", "PayrollRunId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_BranchId_RecognizedAtUtc_CategoryId",
                table: "Expenses",
                columns: new[] { "BranchId", "RecognizedAtUtc", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_BranchId_ReversalOfExpenseId",
                table: "Expenses",
                columns: new[] { "BranchId", "ReversalOfExpenseId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CreatedById",
                table: "Expenses",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_MoneyTransactionId_ExpenseKind",
                table: "Expenses",
                columns: new[] { "MoneyTransactionId", "ExpenseKind" },
                unique: true,
                filter: "[MoneyTransactionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_PayrollRunId",
                table: "Expenses",
                column: "PayrollRunId",
                unique: true,
                filter: "[PayrollRunId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_ReversalOfExpenseId",
                table: "Expenses",
                column: "ReversalOfExpenseId",
                unique: true,
                filter: "[ReversalOfExpenseId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceActivations_ActivatedById",
                table: "FinanceActivations",
                column: "ActivatedById");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyAccounts_BranchId_PaymentMethodId",
                table: "MoneyAccounts",
                columns: new[] { "BranchId", "PaymentMethodId" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyAccounts_BranchId_WalletKey",
                table: "MoneyAccounts",
                columns: new[] { "BranchId", "WalletKey" },
                unique: true,
                filter: "[WalletKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyAccounts_PaymentMethodId",
                table: "MoneyAccounts",
                column: "PaymentMethodId");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyAccounts_TerminalId",
                table: "MoneyAccounts",
                column: "TerminalId",
                unique: true,
                filter: "[TerminalId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyEntries_AccountId_Id",
                table: "MoneyEntries",
                columns: new[] { "AccountId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyEntries_BranchId_AccountId",
                table: "MoneyEntries",
                columns: new[] { "BranchId", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyEntries_BranchId_TransactionId",
                table: "MoneyEntries",
                columns: new[] { "BranchId", "TransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyEntries_ShiftId_Id",
                table: "MoneyEntries",
                columns: new[] { "ShiftId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyEntries_TransactionId_LineNo",
                table: "MoneyEntries",
                columns: new[] { "TransactionId", "LineNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTransactions_ActorId",
                table: "MoneyTransactions",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTransactions_BranchId_Number",
                table: "MoneyTransactions",
                columns: new[] { "BranchId", "Number" },
                unique: true,
                filter: "[Number] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTransactions_BranchId_OccurredAtUtc_Id",
                table: "MoneyTransactions",
                columns: new[] { "BranchId", "OccurredAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTransactions_BranchId_ReversalOfId",
                table: "MoneyTransactions",
                columns: new[] { "BranchId", "ReversalOfId" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTransactions_CustomerPaymentId",
                table: "MoneyTransactions",
                column: "CustomerPaymentId",
                unique: true,
                filter: "[CustomerPaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTransactions_ReversalOfId",
                table: "MoneyTransactions",
                column: "ReversalOfId",
                unique: true,
                filter: "[ReversalOfId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTransactions_SupplierPaymentId_SourceEvent",
                table: "MoneyTransactions",
                columns: new[] { "SupplierPaymentId", "SourceEvent" },
                unique: true,
                filter: "[SupplierPaymentId] IS NOT NULL AND [SourceEvent] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollPayments_BranchId_MoneyTransactionId",
                table: "PayrollPayments",
                columns: new[] { "BranchId", "MoneyTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollPayments_BranchId_PayrollRunId",
                table: "PayrollPayments",
                columns: new[] { "BranchId", "PayrollRunId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollPayments_MoneyTransactionId",
                table: "PayrollPayments",
                column: "MoneyTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayrollPayments_PaidById",
                table: "PayrollPayments",
                column: "PaidById");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRuns_ApprovedById",
                table: "PayrollRuns",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRuns_BranchId_EmployeeId_SalaryTermId",
                table: "PayrollRuns",
                columns: new[] { "BranchId", "EmployeeId", "SalaryTermId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRuns_BranchId_Number",
                table: "PayrollRuns",
                columns: new[] { "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRuns_EmployeeId_SalaryMonth",
                table: "PayrollRuns",
                columns: new[] { "EmployeeId", "SalaryMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SalaryTerms_CreatedById",
                table: "SalaryTerms",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_SalaryTerms_EmployeeId_EffectiveMonth",
                table: "SalaryTerms",
                columns: new[] { "EmployeeId", "EffectiveMonth" },
                unique: true);

            // Keep legacy BranchId properties mutable in EF. A principal alternate key in EF
            // generates temporary branch IDs before AuditInterceptor can assign the current branch.
            // SQL Server still enforces branch equality, including for direct SQL writes.
            migrationBuilder.CreateIndex(
                name: "UX_Terminals_FinanceBranch",
                table: "Terminals",
                columns: new[] { "BranchId", "Id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MoneyAccounts_Terminals_FinanceBranch",
                table: "MoneyAccounts",
                columns: new[] { "BranchId", "TerminalId" },
                principalTable: "Terminals",
                principalColumns: new[] { "BranchId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateIndex(
                name: "UX_Shifts_FinanceBranch",
                table: "Shifts",
                columns: new[] { "BranchId", "Id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MoneyEntries_Shifts_FinanceBranch",
                table: "MoneyEntries",
                columns: new[] { "BranchId", "ShiftId" },
                principalTable: "Shifts",
                principalColumns: new[] { "BranchId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateIndex(
                name: "UX_CustomerPayments_FinanceBranch",
                table: "CustomerPayments",
                columns: new[] { "BranchId", "Id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MoneyTransactions_CustomerPayments_FinanceBranch",
                table: "MoneyTransactions",
                columns: new[] { "BranchId", "CustomerPaymentId" },
                principalTable: "CustomerPayments",
                principalColumns: new[] { "BranchId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateIndex(
                name: "UX_SupplierPayments_FinanceBranch",
                table: "SupplierPayments",
                columns: new[] { "BranchId", "Id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MoneyTransactions_SupplierPayments_FinanceBranch",
                table: "MoneyTransactions",
                columns: new[] { "BranchId", "SupplierPaymentId" },
                principalTable: "SupplierPayments",
                principalColumns: new[] { "BranchId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdvanceDeductions");

            migrationBuilder.DropTable(
                name: "Expenses");

            migrationBuilder.DropTable(
                name: "FinanceActivations");

            migrationBuilder.DropTable(
                name: "MoneyEntries");

            migrationBuilder.DropTable(
                name: "PayrollPayments");

            migrationBuilder.DropTable(
                name: "EmployeeAdvances");

            migrationBuilder.DropTable(
                name: "ExpenseCategories");

            migrationBuilder.DropTable(
                name: "MoneyAccounts");

            migrationBuilder.DropTable(
                name: "PayrollRuns");

            migrationBuilder.DropTable(
                name: "MoneyTransactions");

            migrationBuilder.DropTable(
                name: "SalaryTerms");

            migrationBuilder.DropTable(
                name: "Employees");

            migrationBuilder.DropIndex(name: "UX_Terminals_FinanceBranch", table: "Terminals");
            migrationBuilder.DropIndex(name: "UX_Shifts_FinanceBranch", table: "Shifts");
            migrationBuilder.DropIndex(name: "UX_CustomerPayments_FinanceBranch", table: "CustomerPayments");
            migrationBuilder.DropIndex(name: "UX_SupplierPayments_FinanceBranch", table: "SupplierPayments");
        }
    }
}
