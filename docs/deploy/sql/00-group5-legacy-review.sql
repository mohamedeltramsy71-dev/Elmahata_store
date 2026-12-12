-- Group 5, phase 0. SQL Server. Read only. Run on a consistent copy for cutover review.
-- Do not treat historical activity or the last count as a verified opening balance.
SET NOCOUNT ON;

-- 1. Every branch, including those without registered terminals.
SELECT b.Id AS BranchId, b.IsActive, t.Id AS TerminalId, t.IsActive AS TerminalActive,
       lastClose.Id AS LastClosedShiftId, lastClose.ClosedAtUtc, lastClose.ActualCash,
       lastClose.ExpectedCash, lastClose.Difference
FROM dbo.Branches b
LEFT JOIN dbo.Terminals t ON t.BranchId=b.Id
OUTER APPLY (
    SELECT TOP (1) s.Id, s.ClosedAtUtc, s.ActualCash, s.ExpectedCash, s.Difference
    FROM dbo.Shifts s
    WHERE s.BranchId=b.Id AND s.TerminalId=t.Id AND s.Status=2
    ORDER BY s.ClosedAtUtc DESC, s.Id DESC
) lastClose
ORDER BY b.Id,t.Id;

-- 2. Any result blocks activation of the affected branch.
SELECT BranchId,TerminalId,Id AS OpenShiftId,OpenedAtUtc,OpeningCash
FROM dbo.Shifts WHERE Status=1 OR ClosedAtUtc IS NULL
ORDER BY BranchId,TerminalId,Id;

-- 3. Global methods. A provider name cannot prove the identity of a wallet.
SELECT Id AS MethodId, Name, Kind, IsActive,
       COUNT(*) OVER (PARTITION BY Kind,LOWER(LTRIM(RTRIM(Name)))) AS SameNameCount,
       CASE Kind WHEN 1 THEN 'CASH' WHEN 2 THEN 'VERIFY_WALLET_KEYS' ELSE 'REVIEW_OTHER' END AS RequiredReview
FROM dbo.PaymentMethods ORDER BY Kind,Name,Id;

-- 4. Historical source audit. Amount signs describe original payments only.
-- Voids remain visible. A supplier void does not prove which account handled the reversal.
;WITH payments AS (
    SELECT 'Customer' AS SourceType,Id AS PaymentId,BranchId,ShiftId,PaymentMethodId,
           PaymentMethodKindSnapshot AS KindAtPosting,PostedAtUtc AS EventUtc,
           CASE Direction WHEN 1 THEN Amount WHEN 2 THEN -Amount END AS OriginalSignedAmount,
           ReversalOfPaymentId,CAST(NULL AS tinyint) AS SupplierStatus,
           CAST(NULL AS datetime2) AS VoidedAtUtc
    FROM dbo.CustomerPayments
    UNION ALL
    SELECT 'Supplier',Id,BranchId,ShiftId,PaymentMethodId,PaymentMethodKindSnapshot,PaidAtUtc,
           CASE Direction WHEN 1 THEN -Amount WHEN 2 THEN Amount END,
           NULL,Status,VoidedAtUtc
    FROM dbo.SupplierPayments
)
SELECT p.*,m.Kind AS CurrentKind,
       CASE WHEN p.KindAtPosting=1 THEN t.Id END AS CandidateDrawerTerminalId,
       CASE WHEN p.KindAtPosting=1 AND p.ShiftId IS NULL THEN 'CASH_NO_SHIFT'
            WHEN p.KindAtPosting=1 AND t.Id IS NULL THEN 'CHECK_SHIFT_BRANCH_TERMINAL'
            WHEN p.KindAtPosting=1 THEN 'DRAWER_BY_SHIFT'
            WHEN p.KindAtPosting=2 THEN 'WALLET_NEEDS_EVIDENCE'
            ELSE 'REVIEW_OTHER' END AS MappingReview,
       CASE WHEN m.Id IS NULL OR m.Kind<>p.KindAtPosting THEN 1 ELSE 0 END AS CheckMethod,
       CASE WHEN p.SupplierStatus=2 THEN 'VERIFY_ACTUAL_REVERSAL_ACCOUNT'
            WHEN p.ReversalOfPaymentId IS NOT NULL THEN 'CUSTOMER_REVERSAL' END AS ReversalReview
FROM payments p
LEFT JOIN dbo.Shifts s ON s.Id=p.ShiftId AND s.BranchId=p.BranchId
LEFT JOIN dbo.Terminals t ON t.Id=s.TerminalId AND t.BranchId=p.BranchId
LEFT JOIN dbo.PaymentMethods m ON m.Id=p.PaymentMethodId
ORDER BY p.BranchId,p.EventUtc,p.SourceType,p.PaymentId;
