-- @sourceKeys is a JSON array of order and reservation keys. Only public codes enter the receipt text.
WITH Requested AS (
    SELECT [value] SourceKey,
           LEFT([value], CHARINDEX(':', [value]) - 1) Kind,
           SUBSTRING([value], CHARINDEX(':', [value]) + 1, 100) SourceId
    FROM OPENJSON(@sourceKeys)
),
OrderItems AS (
    SELECT o.Id OrderId, os.Id StoreLine, s.Name StoreName, p.Id ProductId, p.Name ProductName,
           SUM(CONVERT(bigint, i.Count)) Quantity, MIN(i.Id) FirstLine
    FROM Requested k
    JOIN dbo.ProductOrders o ON k.Kind = 'ProductOrder' AND o.Id = k.SourceId
    JOIN dbo.ProductOrderStores os ON os.ProductOrderId = o.Id AND os.Deleted = 0
    JOIN dbo.Stores s ON s.Id = os.StoreId
    JOIN dbo.ProductOrderItems i ON i.ProductOrderStoreId = os.Id AND i.Deleted = 0 AND i.Count > 0
    JOIN dbo.ProductItems pi ON pi.Id = i.ProductItemId
    JOIN dbo.Products p ON p.Id = pi.ProductId
    GROUP BY o.Id, os.Id, s.Name, p.Id, p.Name
),
ProductLabels AS (
    SELECT i.*, TRANSLATE(CONVERT(nvarchar(24), Quantity), N'0123456789', N'۰۱۲۳۴۵۶۷۸۹') Units,
           CASE WHEN pos > 0 AND LEFT(ProductName, pos) COLLATE Latin1_General_100_BIN2 LIKE N'%[آ-ی]%'
                AND SUBSTRING(ProductName, pos + 1, LEN(ProductName)) COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[آ-ی]%'
                THEN LEFT(ProductName, pos - 1) ELSE ProductName END CompactName
    FROM OrderItems i
    CROSS APPLY (VALUES (PATINDEX(N'% [A-Za-z]%', ProductName COLLATE Latin1_General_100_BIN2))) english(pos)
),
ShopLists AS (
    SELECT OrderId, StoreLine,
           CONCAT(N'فروشگاه «', StoreName, N'»، ',
               STRING_AGG(CONVERT(nvarchar(max), CONCAT(ProductName, N' (', Units, N' عدد)')), N'، ')
                   WITHIN GROUP (ORDER BY FirstLine)) ShopText,
           CONCAT(StoreName, N' | ', STRING_AGG(CONVERT(nvarchar(max), CONCAT(CompactName, N' ×', Units)), N'، ')
                   WITHIN GROUP (ORDER BY FirstLine)) CompactShop
    FROM ProductLabels GROUP BY OrderId, StoreLine, StoreName
),
Orders AS (
    SELECT OrderId, STRING_AGG(CONVERT(nvarchar(max), ShopText), N' | ') WITHIN GROUP (ORDER BY StoreLine) Shops,
           STRING_AGG(CONVERT(nvarchar(max), CompactShop), N' | ') WITHIN GROUP (ORDER BY StoreLine) CompactShops
    FROM ShopLists GROUP BY OrderId
),
-- For older bookings without item rows, the header contains the original selected service and package.
BookingLines AS (
    SELECT k.SourceKey, k.Kind, r.ReserveCode, N'کلینیک' VenueType, v.Name VenueName,
           i.Id LineId, a.Name ServiceName,
           COALESCE(NULLIF(TRIM(i.PackageName), N''), pkg.Name) PackageName,
           CASE WHEN i.AddedAfterPayment = 1 AND k.Kind = 'ClinicReserve' THEN 0
                WHEN i.Status = 3 AND k.Kind = 'ClinicReserveDebt' THEN 0
                WHEN i.Status = 3 THEN -1
                ELSE 1 END IncludeLine,
           CASE WHEN i.Status = 3 THEN N' (لغوشده)' ELSE N'' END StatusLabel
    FROM Requested k
    JOIN dbo.ClinicReserves r ON k.Kind IN ('ClinicReserve', 'ClinicReserveDebt') AND r.Id = TRY_CONVERT(bigint, k.SourceId)
    JOIN dbo.Clinics v ON v.Id = r.ClinicId
    LEFT JOIN dbo.ClinicReserveItems i ON i.ClinicReserveId = r.Id
    LEFT JOIN dbo.ClinicServices svc ON svc.Id = COALESCE(i.ClinicServiceId, r.ClinicServiceId)
    LEFT JOIN dbo.Assistances a ON a.Id = svc.AssistanceId
    LEFT JOIN dbo.ClinicServicePackages pkg ON pkg.Id = COALESCE(i.ClinicServicePackageId, r.ClinicServicePackageId)
    UNION ALL
    SELECT k.SourceKey, k.Kind, r.ReserveCode, N'مرکز مربیگری' VenueType, v.Name VenueName,
           i.Id LineId, a.Name ServiceName,
           COALESCE(NULLIF(TRIM(i.PackageName), N''), pkg.Name) PackageName,
           1 IncludeLine, N'' StatusLabel
    FROM Requested k
    JOIN dbo.CoachReserves r ON k.Kind IN ('CoachReserve', 'CoachReserveDebt') AND r.Id = TRY_CONVERT(bigint, k.SourceId)
    JOIN dbo.Coaches v ON v.Id = r.CoachId
    LEFT JOIN dbo.CoachReserveItems i ON i.CoachReserveId = r.Id
    LEFT JOIN dbo.CoachServices svc ON svc.Id = COALESCE(i.CoachServiceId, r.CoachServiceId)
    LEFT JOIN dbo.Assistances a ON a.Id = svc.AssistanceId
    LEFT JOIN dbo.CoachServicePackages pkg ON pkg.Id = COALESCE(i.CoachServicePackageId, r.CoachServicePackageId)
    UNION ALL
    SELECT k.SourceKey, k.Kind, r.ReserveCode, N'آرایشگاه' VenueType, v.Name VenueName,
           i.Id LineId, a.Name ServiceName,
           pkg.Name PackageName,
           1 IncludeLine, N'' StatusLabel
    FROM Requested k
    JOIN dbo.GroomerReserves r ON k.Kind IN ('GroomerReserve', 'GroomerReserveDebt') AND r.Id = TRY_CONVERT(bigint, k.SourceId)
    JOIN dbo.Groomers v ON v.Id = r.GroomerId
    LEFT JOIN dbo.GroomerReserveItems i ON i.GroomerReserveId = r.Id
    LEFT JOIN dbo.GroomerServices svc ON svc.Id = COALESCE(i.GroomerServiceId, r.GroomerServiceId)
    LEFT JOIN dbo.Assistances a ON a.Id = svc.AssistanceId
    LEFT JOIN dbo.GroomerServicePackages pkg ON pkg.Id = COALESCE(i.GroomerServicePackageId, r.GroomerServicePackageId)
),
ServiceLabels AS (
    SELECT b.*, MAX(IncludeLine) OVER (PARTITION BY SourceKey) BestLine,
           CASE WHEN split > 0 AND RIGHT(label, 1) = N')'
                AND LEFT(label, split) COLLATE Latin1_General_100_BIN2 LIKE N'%[آ-ی]%'
                AND SUBSTRING(label, split + 1, LEN(label)) COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[آ-ی]%'
                THEN LEFT(label, split - 1) ELSE label END CompactPackage
    FROM BookingLines b
    CROSS APPLY (VALUES (COALESCE(NULLIF(TRIM(PackageName), N''), NULLIF(TRIM(ServiceName), N'')))) names(label)
    CROSS APPLY (VALUES (PATINDEX(N'% ([A-Za-z]%', COALESCE(label, N'') COLLATE Latin1_General_100_BIN2))) english(split)
),
Bookings AS (
    SELECT SourceKey, Kind, ReserveCode, VenueType, VenueName,
           STRING_AGG(CONVERT(nvarchar(max),
               CASE WHEN IncludeLine = 1 OR (IncludeLine = -1 AND BestLine < 1) THEN CONCAT(CONCAT_WS(N' – ', NULLIF(TRIM(ServiceName), N''),
                   CASE WHEN TRIM(PackageName) <> TRIM(COALESCE(ServiceName, N'')) THEN NULLIF(TRIM(PackageName), N'') END), StatusLabel) END),
               N'، ') WITHIN GROUP (ORDER BY LineId) Services,
           STRING_AGG(CONVERT(nvarchar(max), CASE WHEN IncludeLine = 1 OR (IncludeLine = -1 AND BestLine < 1)
               THEN CompactPackage + StatusLabel END),
               N'، ') WITHIN GROUP (ORDER BY LineId) Packages
    FROM ServiceLabels GROUP BY SourceKey, Kind, ReserveCode, VenueType, VenueName
),
Captions AS (
    SELECT k.SourceKey,
           CONCAT(N'سفارش ', TRIM(o.OrderCode), N' | ', COALESCE(items.Shops, N'قلم فعالی در سفارش ثبت نشده')) FullText,
           CONCAT(TRIM(o.OrderCode), N' | ', items.CompactShops) CompactText
    FROM Requested k JOIN dbo.ProductOrders o ON k.Kind = 'ProductOrder' AND o.Id = k.SourceId
    LEFT JOIN Orders items ON items.OrderId = o.Id
    UNION ALL
    SELECT SourceKey, CONCAT(CASE WHEN Kind LIKE '%Debt' THEN N'پرداخت بدهی رزرو ' ELSE N'رزرو ' END,
               TRIM(ReserveCode), N' | ', VenueType, N' «', VenueName, N'» | ',
               COALESCE(NULLIF(Services, N''), N'خدمت فعالی ثبت نشده')),
           CONCAT(CASE WHEN Kind LIKE '%Debt' THEN N'بدهی ' END, TRIM(ReserveCode), N' | ', VenueName, N' | ', Packages)
    FROM Bookings
)
SELECT SourceKey, CASE WHEN DATALENGTH(FullText) <= 398 THEN FullText ELSE CompactText END Description,
       FullText
FROM Captions;
