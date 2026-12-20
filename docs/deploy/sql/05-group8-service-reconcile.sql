-- Run after AddServiceProviderSchema against a restored or otherwise consistent database.
-- Result 1 contains integrity issues. Result 2 contains overdue open days and is operational only.
-- Set this to the application's current business date for a live backlog review.
-- When NULL, the latest recorded business date is used as the review boundary.
SET NOCOUNT ON;

DECLARE @AsOfBusinessDate date = NULL;

IF @AsOfBusinessDate IS NULL
BEGIN
    SELECT @AsOfBusinessDate = MAX(BusinessDate)
    FROM (
        SELECT StartDate AS BusinessDate FROM dbo.ServiceMachines
        UNION ALL SELECT BusinessDate FROM dbo.ServiceOperations
    ) AS dates;
END;

WITH RankedClosures AS (
    SELECT c.*, ROW_NUMBER() OVER (
        PARTITION BY c.BranchId, c.MachineId, c.BusinessDate ORDER BY c.Revision DESC, c.Id DESC
    ) AS Latest
    FROM dbo.ServiceDayClosures AS c
),
CurrentClosures AS (
    SELECT * FROM RankedClosures WHERE Latest = 1
),
TopUpTotals AS (
    SELECT BranchId, MachineId, BusinessDate, SUM(SignedAmount) AS ExpectedNet
    FROM dbo.ServiceTopUps
    GROUP BY BranchId, MachineId, BusinessDate
),
OperationMovements AS (
    SELECT OperationRowId, SUM(CASE WHEN SignedAmount > 0 THEN 1 ELSE 0 END) AS Credits,
        SUM(CASE WHEN SignedAmount < 0 THEN 1 ELSE 0 END) AS Reversals,
        MIN([LineNo]) AS FirstLine, MAX([LineNo]) AS LastLine,
        MAX(CASE WHEN SignedAmount < 0 THEN [LineNo] END) AS ReversalLine
    FROM dbo.ServiceTopUps
    GROUP BY OperationRowId
),
OperationClosures AS (
    SELECT c.OperationRowId,
        SUM(CASE WHEN c.BusinessDate = o.BusinessDate THEN 1 ELSE 0 END) AS SameDay,
        SUM(CASE WHEN DATEDIFF(day, o.BusinessDate, c.BusinessDate) = 1 THEN 1 ELSE 0 END) AS FollowingDay,
        COUNT(*) AS Total
    FROM dbo.ServiceDayClosures AS c
    JOIN dbo.ServiceOperations AS o ON o.Id = c.OperationRowId
    GROUP BY c.OperationRowId
),
Issues AS (
    SELECT 'machine_provider_scope' AS Code, m.BranchId, m.Id AS MachineId, m.StartDate AS BusinessDate, m.Id AS RecordId
    FROM dbo.ServiceMachines AS m
    LEFT JOIN dbo.ServiceProviders AS p ON p.Id = m.ProviderId AND p.BranchId = m.BranchId
    WHERE p.Id IS NULL
    UNION ALL
    SELECT 'operation_machine_scope', o.BranchId, o.MachineId, o.BusinessDate, o.Id
    FROM dbo.ServiceOperations AS o
    LEFT JOIN dbo.ServiceMachines AS m ON m.Id = o.MachineId AND m.BranchId = o.BranchId
    WHERE m.Id IS NULL
    UNION ALL
    SELECT 'operation_date_outside_activity', o.BranchId, o.MachineId, o.BusinessDate, o.Id
    FROM dbo.ServiceOperations AS o
    JOIN dbo.ServiceMachines AS m ON m.Id = o.MachineId AND m.BranchId = o.BranchId
    WHERE o.BusinessDate < m.StartDate OR o.BusinessDate > m.RetiredOn
    UNION ALL
    SELECT 'top_up_operation_scope_or_date', t.BranchId, t.MachineId, t.BusinessDate, t.Id
    FROM dbo.ServiceTopUps AS t
    LEFT JOIN dbo.ServiceOperations AS o ON o.Id = t.OperationRowId AND o.BranchId = t.BranchId
        AND o.MachineId = t.MachineId AND o.BusinessDate = t.BusinessDate
    WHERE o.Id IS NULL
    UNION ALL
    SELECT 'closure_operation_scope', c.BranchId, c.MachineId, c.BusinessDate, c.Id
    FROM dbo.ServiceDayClosures AS c
    LEFT JOIN dbo.ServiceOperations AS o ON o.Id = c.OperationRowId AND o.BranchId = c.BranchId AND o.MachineId = c.MachineId
    WHERE o.Id IS NULL
    UNION ALL
    SELECT 'invalid_reversal', t.BranchId, t.MachineId, t.BusinessDate, t.Id
    FROM dbo.ServiceTopUps AS t
    LEFT JOIN dbo.ServiceTopUps AS original ON original.Id = t.ReversalOfId
        AND original.BranchId = t.BranchId AND original.MachineId = t.MachineId AND original.BusinessDate = t.BusinessDate
    WHERE t.SignedAmount = 0 OR (t.SignedAmount > 0 AND t.ReversalOfId IS NOT NULL)
       OR (t.SignedAmount < 0 AND (original.Id IS NULL OR original.SignedAmount <= 0
           OR original.ReversalOfId IS NOT NULL OR t.SignedAmount <> -original.SignedAmount))
    UNION ALL
    SELECT 'duplicate_reversal', MIN(BranchId), MIN(MachineId), MIN(BusinessDate), ReversalOfId
    FROM dbo.ServiceTopUps
    WHERE ReversalOfId IS NOT NULL
    GROUP BY ReversalOfId
    HAVING COUNT_BIG(*) > 1
    UNION ALL
    SELECT 'operation_shape', o.BranchId, o.MachineId, o.BusinessDate, o.Id
    FROM dbo.ServiceOperations AS o
    LEFT JOIN OperationMovements AS t ON t.OperationRowId = o.Id
    LEFT JOIN OperationClosures AS c ON c.OperationRowId = o.Id
    WHERE NOT (
        (o.Kind = 1 AND ISNULL(t.Credits, 0) = 1 AND t.Reversals = 0 AND c.OperationRowId IS NULL)
        OR (o.Kind = 2 AND ISNULL(t.Reversals, 0) = 1 AND t.Credits = 0 AND c.OperationRowId IS NULL)
        OR (o.Kind = 3 AND t.OperationRowId IS NULL AND ISNULL(c.SameDay, 0) = 1 AND c.Total = 1)
        OR (o.Kind = 4 AND ISNULL(t.Credits, 0) <= 1 AND ISNULL(t.Reversals, 0) <= 1
            AND (t.OperationRowId IS NOT NULL OR ISNULL(c.SameDay, 0) = 1)
            AND (c.OperationRowId IS NULL OR (c.SameDay = 1 AND c.FollowingDay <= 1 AND c.Total = c.SameDay + c.FollowingDay))
            AND (t.LastLine IS NULL OR t.LastLine = 1 OR t.ReversalLine = 1))
    ) OR (t.FirstLine IS NOT NULL AND (t.FirstLine <> 1 OR t.LastLine <> t.Credits + t.Reversals))
    UNION ALL
    SELECT 'closure_activity_range', c.BranchId, c.MachineId, c.BusinessDate, c.Id
    FROM CurrentClosures AS c
    JOIN dbo.ServiceMachines AS m ON m.BranchId = c.BranchId AND m.Id = c.MachineId
    WHERE c.BusinessDate < m.StartDate OR c.BusinessDate > m.RetiredOn
    UNION ALL
    SELECT 'revision_chain', c.BranchId, c.MachineId, c.BusinessDate, c.Id
    FROM dbo.ServiceDayClosures AS c
    LEFT JOIN dbo.ServiceDayClosures AS prior ON prior.Id = c.SupersedesId AND prior.BranchId = c.BranchId
        AND prior.MachineId = c.MachineId AND prior.BusinessDate = c.BusinessDate
    WHERE c.Revision < 1 OR (c.Revision = 1 AND c.SupersedesId IS NOT NULL)
        OR (c.Revision > 1 AND (prior.Id IS NULL OR prior.Revision <> c.Revision - 1))
    UNION ALL
    SELECT 'closure_source', c.BranchId, c.MachineId, c.BusinessDate, c.Id
    FROM dbo.ServiceDayClosures AS c
    JOIN dbo.ServiceOperations AS o ON o.Id = c.OperationRowId
    LEFT JOIN dbo.ServiceDayClosures AS sourceDay ON sourceDay.OperationRowId = o.Id AND sourceDay.BusinessDate = o.BusinessDate
    LEFT JOIN dbo.ServiceDayClosures AS sourcePrior ON sourcePrior.Id = sourceDay.SupersedesId
    LEFT JOIN dbo.ServiceDayClosures AS closurePrior ON closurePrior.Id = c.SupersedesId
    WHERE (c.Revision = 1 AND o.Kind <> 3) OR (c.Revision > 1 AND o.Kind <> 4)
        OR (DATEDIFF(day, o.BusinessDate, c.BusinessDate) = 1 AND
            (sourcePrior.Id IS NULL OR closurePrior.Id IS NULL OR sourcePrior.ClosingBalance = sourceDay.ClosingBalance
                OR c.OpeningBalance <> sourceDay.ClosingBalance OR c.ClosingBalance <> closurePrior.ClosingBalance
                OR c.NetTopUps <> closurePrior.NetTopUps))
    UNION ALL
    SELECT 'negative_daily_top_ups', t.BranchId, t.MachineId, t.BusinessDate, NULL
    FROM TopUpTotals AS t
    WHERE t.ExpectedNet < 0
    UNION ALL
    SELECT 'closure_top_up_total', c.BranchId, c.MachineId, c.BusinessDate, c.Id
    FROM CurrentClosures AS c
    LEFT JOIN TopUpTotals AS t ON t.BranchId = c.BranchId AND t.MachineId = c.MachineId AND t.BusinessDate = c.BusinessDate
    WHERE c.NetTopUps <> ISNULL(t.ExpectedNet, 0)
    UNION ALL
    SELECT 'closure_opening_balance', c.BranchId, c.MachineId, c.BusinessDate, c.Id
    FROM CurrentClosures AS c
    JOIN dbo.ServiceMachines AS m ON m.BranchId = c.BranchId AND m.Id = c.MachineId
    LEFT JOIN CurrentClosures AS previous ON previous.BranchId = c.BranchId AND previous.MachineId = c.MachineId
        AND previous.BusinessDate = DATEADD(day, -1, NULLIF(c.BusinessDate, CONVERT(date, '00010101', 112)))
    WHERE (c.BusinessDate = m.StartDate AND c.OpeningBalance <> m.InitialBalance)
        OR (c.BusinessDate > m.StartDate AND (previous.Id IS NULL OR c.OpeningBalance <> previous.ClosingBalance))
    UNION ALL
    SELECT 'closure_consumption', c.BranchId, c.MachineId, c.BusinessDate, c.Id
    FROM dbo.ServiceDayClosures AS c
    WHERE c.OpeningBalance < 0 OR c.NetTopUps < 0 OR c.ClosingBalance < 0 OR c.ConsumedAmount < 0
        OR c.ConsumedAmount <> c.OpeningBalance + c.NetTopUps - c.ClosingBalance
    UNION ALL
    SELECT 'retirement_balance', m.BranchId, m.Id, m.RetiredOn, c.Id
    FROM dbo.ServiceMachines AS m
    LEFT JOIN CurrentClosures AS c ON c.BranchId = m.BranchId AND c.MachineId = m.Id AND c.BusinessDate = m.RetiredOn
    WHERE m.RetiredOn IS NOT NULL AND (c.Id IS NULL OR c.ClosingBalance <> 0)
    UNION ALL
    SELECT 'disabled_provider_active_machine', m.BranchId, m.Id, m.StartDate, p.Id
    FROM dbo.ServiceMachines AS m
    JOIN dbo.ServiceProviders AS p ON p.BranchId = m.BranchId AND p.Id = m.ProviderId
    WHERE p.DisabledAtUtc IS NOT NULL AND m.RetiredOn IS NULL
)
SELECT Code, BranchId, MachineId, BusinessDate, RecordId
FROM Issues
ORDER BY BranchId, MachineId, BusinessDate, Code, RecordId;

-- Backlog counts gaps before the review day, excluding dates outside the active interval.
WITH Windows AS (
    SELECT m.BranchId, m.Id AS MachineId, m.StartDate,
        CASE WHEN m.RetiredOn < @AsOfBusinessDate THEN m.RetiredOn
             ELSE DATEADD(day, -1, NULLIF(@AsOfBusinessDate, CONVERT(date, '00010101', 112))) END AS LastDate
    FROM dbo.ServiceMachines AS m
    WHERE m.StartDate < @AsOfBusinessDate
),
ClosedDates AS (
    SELECT DISTINCT w.BranchId, w.MachineId, w.StartDate, c.BusinessDate
    FROM Windows AS w
    JOIN dbo.ServiceDayClosures AS c ON c.BranchId = w.BranchId AND c.MachineId = w.MachineId
        AND c.BusinessDate BETWEEN w.StartDate AND w.LastDate
),
Numbered AS (
    SELECT *, ROW_NUMBER() OVER (PARTITION BY BranchId, MachineId ORDER BY BusinessDate) AS DayNumber
    FROM ClosedDates
),
Coverage AS (
    SELECT BranchId, MachineId, COUNT(*) AS ClosedDays,
        MIN(CASE WHEN DATEDIFF(day, StartDate, BusinessDate) + 1 <> DayNumber THEN CONVERT(int, DayNumber) END) AS FirstGap
    FROM Numbered
    GROUP BY BranchId, MachineId
)
SELECT w.BranchId, w.MachineId, DATEADD(day, ISNULL(c.FirstGap - 1, ISNULL(c.ClosedDays, 0)), w.StartDate) AS FirstMissingDate,
    DATEDIFF(day, w.StartDate, w.LastDate) + 1 - ISNULL(c.ClosedDays, 0) AS OpenMachineDays
FROM Windows AS w
LEFT JOIN Coverage AS c ON c.BranchId = w.BranchId AND c.MachineId = w.MachineId
WHERE DATEDIFF(day, w.StartDate, w.LastDate) + 1 > ISNULL(c.ClosedDays, 0)
ORDER BY w.BranchId, w.MachineId;
