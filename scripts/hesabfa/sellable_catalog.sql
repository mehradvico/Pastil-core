SET NOCOUNT ON;
WITH Catalog AS (
SELECT CONCAT('productItem:',i.Id) RowKey,p.Id ProviderId,'store' VenueKind,s.Id VenueId,s.Name VenueName,
 CONCAT(g.Name,CASE WHEN NULLIF(v1.Name,'') IS NULL THEN '' ELSE N' — '+v1.Name END,
 CASE WHEN NULLIF(v2.Name,'') IS NULL THEN '' ELSE N' — '+v2.Name END) Name,
 0 ItemType,N'عدد' Unit,CONVERT(decimal(18,2),i.Price) Price
FROM dbo.ProductItems i
JOIN dbo.Products g ON g.Id=i.ProductId AND g.Deleted=0 AND g.Active=1 AND g.StatusId=8 AND g.CategoryId IS NOT NULL
JOIN dbo.Stores s ON s.Id=i.StoreId AND s.Deleted=0 AND s.Active=1 AND s.Approved=1
JOIN dbo.Providers p ON p.Id=s.ProviderId AND p.Deleted=0 AND p.Active=1 AND p.Approved=1
LEFT JOIN dbo.VarietyItems v1 ON v1.Id=i.VarietyItemId
LEFT JOIN dbo.VarietyItems v2 ON v2.Id=i.VarietyItem2Id
WHERE i.Deleted=0 AND i.Active=1 AND i.SystemActive=1 AND i.Quantity>0 AND i.Price>0
UNION ALL
SELECT CASE WHEN t.Id IS NULL THEN CONCAT('clinicPackage:',k.Id) ELSE CONCAT('clinicPackageType:',t.Id) END,
 p.Id,'clinic',v.Id,v.Name,CONCAT(a.Name,N' — ',k.Name,
 CASE t.Mode WHEN 37 THEN N' — آنلاین' WHEN 38 THEN N' — حضوری' WHEN 39 THEN N' — در محل' ELSE N'' END),1,N'خدمت',CONVERT(decimal(18,2),COALESCE(t.Price,k.Price))
FROM dbo.ClinicServicePackages k
LEFT JOIN dbo.ClinicServicePackageTypes t ON t.ClinicServicePackageId=k.Id AND t.Deleted=0
JOIN dbo.ClinicServices s ON s.Id=k.ClinicServiceId AND s.Deleted=0 AND s.Active=1 AND s.Approved=1
JOIN dbo.Assistances a ON a.Id=s.AssistanceId AND a.Deleted=0
JOIN dbo.Clinics v ON v.Id=s.ClinicId AND v.Deleted=0 AND v.Active=1 AND v.Approved=1
JOIN dbo.Providers p ON p.Id=v.ProviderId AND p.Deleted=0 AND p.Active=1 AND p.Approved=1
WHERE k.Deleted=0 AND k.Active=1 AND COALESCE(t.Price,k.Price)>0
 AND ((t.Id IS NULL AND (v.ServiceOnline=1 OR v.ServiceInPerson=1 OR v.ServiceAtHome=1))
 OR (t.Mode=37 AND v.ServiceOnline=1) OR (t.Mode=38 AND v.ServiceInPerson=1) OR (t.Mode=39 AND v.ServiceAtHome=1))
UNION ALL
SELECT CONCAT('groomerPackage:',k.Id),p.Id,'groomer',v.Id,v.Name,CONCAT(a.Name,N' — ',k.Name),1,N'خدمت',CONVERT(decimal(18,2),k.Price)
FROM dbo.GroomerServicePackages k
JOIN dbo.GroomerServices s ON s.Id=k.GroomerServiceId AND s.Deleted=0 AND s.Active=1 AND s.Approved=1
JOIN dbo.Assistances a ON a.Id=s.AssistanceId AND a.Deleted=0
JOIN dbo.Groomers v ON v.Id=s.GroomerId AND v.Deleted=0 AND v.Active=1 AND v.Approved=1
JOIN dbo.Providers p ON p.Id=v.ProviderId AND p.Deleted=0 AND p.Active=1 AND p.Approved=1
WHERE k.Deleted=0 AND k.Active=1 AND k.Price>0
UNION ALL
SELECT CASE WHEN t.Id IS NULL THEN CONCAT('coachPackage:',k.Id) ELSE CONCAT('coachPackageType:',t.Id) END,
 p.Id,'coach',v.Id,v.Name,CONCAT(a.Name,N' — ',k.Name,
 CASE t.Mode WHEN 37 THEN N' — آنلاین' WHEN 38 THEN N' — پانسیون آموزشی' WHEN 39 THEN N' — در محل' ELSE N'' END),1,N'خدمت',
 CONVERT(decimal(18,2),COALESCE(t.Price,k.Price)+CASE WHEN t.Mode=38 THEN ROUND(CASE WHEN t.DailyPrice>0 THEN t.DailyPrice ELSE 0 END * CASE WHEN t.StayDays>0 THEN t.StayDays ELSE 0 END,0) ELSE 0 END)
FROM dbo.CoachServicePackages k
LEFT JOIN dbo.CoachServicePackageTypes t ON t.CoachServicePackageId=k.Id AND t.Deleted=0
JOIN dbo.CoachServices s ON s.Id=k.CoachServiceId AND s.Deleted=0 AND s.Active=1 AND s.Approved=1
JOIN dbo.Assistances a ON a.Id=s.AssistanceId AND a.Deleted=0
JOIN dbo.Coaches v ON v.Id=s.CoachId AND v.Deleted=0 AND v.Active=1 AND v.Approved=1
JOIN dbo.Providers p ON p.Id=v.ProviderId AND p.Deleted=0 AND p.Active=1 AND p.Approved=1
WHERE k.Deleted=0 AND k.Active=1 AND COALESCE(t.Price,k.Price)+CASE WHEN t.Mode=38 THEN ROUND(CASE WHEN t.DailyPrice>0 THEN t.DailyPrice ELSE 0 END * CASE WHEN t.StayDays>0 THEN t.StayDays ELSE 0 END,0) ELSE 0 END>0
 AND ((t.Id IS NULL AND (v.ServiceOnline=1 OR v.ServiceInPerson=1 OR v.ServiceAtHome=1))
 OR (t.Mode=37 AND v.ServiceOnline=1) OR (t.Mode=38 AND v.ServiceInPerson=1) OR (t.Mode=39 AND v.ServiceAtHome=1))
UNION ALL
SELECT CONCAT('schoolCourse:',k.Id),p.Id,'school',v.Id,v.Name,k.Name,1,N'دوره',CONVERT(decimal(18,2),k.Price)
FROM dbo.SchoolCourses k
JOIN dbo.Schools v ON v.Id=k.SchoolId AND v.Deleted=0 AND v.Active=1 AND v.Approve=1
JOIN dbo.Providers p ON p.Id=v.ProviderId AND p.Deleted=0 AND p.Active=1 AND p.Approved=1
WHERE k.Deleted=0 AND k.Active=1 AND k.Price>0
UNION ALL
SELECT CASE WHEN rate.Id IS NULL THEN CONCAT('pansionNight:',v.Id) ELSE CONCAT('pansionPetNight:',rate.Id) END,
 p.Id,'pansion',v.Id,v.Name,CONCAT(N'اقامت شبانه — ',v.Name,CASE WHEN rate.Id IS NULL THEN '' ELSE N' — '+pet.Name+N' '+COALESCE(rate.PetSize,'') END),
 1,N'شب',CONVERT(decimal(18,2),CASE WHEN rate.PansionPrice>0 THEN rate.PansionPrice ELSE v.PansionPrice END)
FROM dbo.Pansions v JOIN dbo.Providers p ON p.Id=v.ProviderId AND p.Deleted=0 AND p.Active=1 AND p.Approved=1
LEFT JOIN dbo.PansionPets rate ON rate.PansionId=v.Id AND rate.Deleted=0
LEFT JOIN dbo.Pets pet ON pet.Id=rate.PetId
WHERE v.Deleted=0 AND v.Active=1 AND v.Approve=1 AND (v.IsDaycare IS NULL OR v.IsDaycare=0)
 AND CASE WHEN rate.PansionPrice>0 THEN rate.PansionPrice ELSE v.PansionPrice END>0
 AND (rate.Id IS NULL OR (pet.Deleted=0 AND pet.Active=1))
UNION ALL
SELECT CASE WHEN rate.Id IS NULL THEN CONCAT('pansionDaycare:',v.Id) ELSE CONCAT('pansionPetDaycare:',rate.Id) END,
 p.Id,'pansion',v.Id,v.Name,CONCAT(N'نگهداری ساعتی — ',v.Name,CASE WHEN rate.Id IS NULL THEN '' ELSE N' — '+pet.Name+N' '+COALESCE(rate.PetSize,'') END),
 1,N'ساعت',CONVERT(decimal(18,2),CASE WHEN rate.SchoolPrice>0 THEN rate.SchoolPrice ELSE v.SchoolPrice END)
FROM dbo.Pansions v JOIN dbo.Providers p ON p.Id=v.ProviderId AND p.Deleted=0 AND p.Active=1 AND p.Approved=1
LEFT JOIN dbo.PansionPets rate ON rate.PansionId=v.Id AND rate.Deleted=0
LEFT JOIN dbo.Pets pet ON pet.Id=rate.PetId
WHERE v.Deleted=0 AND v.Active=1 AND v.Approve=1 AND (v.IsDaycare IS NULL OR v.IsDaycare=1)
 AND CASE WHEN rate.SchoolPrice>0 THEN rate.SchoolPrice ELSE v.SchoolPrice END>0
 AND (rate.Id IS NULL OR (pet.Deleted=0 AND pet.Active=1))
UNION ALL
SELECT CONCAT('consultationPackage:',k.Id),p.Id,
 CASE WHEN c.Id IS NOT NULL THEN 'clinic' WHEN v.Id IS NOT NULL THEN 'coach' ELSE 'provider' END,
 COALESCE(c.Id,v.Id,p.Id),COALESCE(c.Name,v.Name,N'مشاوره ارائه‌دهنده'),
 CONCAT(k.Name,N' — ',CASE k.ChannelId WHEN 1 THEN N'چت' WHEN 2 THEN N'تماس درون‌برنامه' WHEN 3 THEN N'تماس تصویری' WHEN 4 THEN N'تماس تلفنی' ELSE N'مشاوره' END,N' — ',k.DurationMinutes,N' دقیقه'),
 1,N'جلسه',CONVERT(decimal(18,2),k.Price)
FROM dbo.ConsultationPackages k
LEFT JOIN dbo.Clinics c ON c.Id=k.ClinicId
LEFT JOIN dbo.Coaches v ON v.Id=k.CoachId
JOIN dbo.Providers p ON p.Id=COALESCE(c.ProviderId,v.ProviderId,k.ProviderId) AND p.Deleted=0 AND p.Active=1 AND p.Approved=1
WHERE k.Deleted=0 AND k.Active=1 AND k.Approved=1 AND k.Price>0
 AND (k.ProviderId IS NULL OR k.ProviderId=p.Id) AND NOT(k.ClinicId IS NOT NULL AND k.CoachId IS NOT NULL)
 AND (k.ClinicId IS NULL OR (c.Id IS NOT NULL AND c.Deleted=0 AND c.Active=1 AND c.Approved=1))
 AND (k.CoachId IS NULL OR (v.Id IS NOT NULL AND v.Deleted=0 AND v.Active=1 AND v.Approved=1))
)
SELECT c.RowKey,c.ProviderId,c.VenueKind,c.VenueId,c.VenueName,c.Name,c.ItemType,c.Unit,c.Price,
 COALESCE(NULLIF(LTRIM(RTRIM(CONCAT(u.FirstName,N' ',u.LastName))),N''),
          NULLIF(LTRIM(RTRIM(CONCAT(approved.FirstName,N' ',approved.LastName))),N'')) ProviderName
FROM Catalog c
JOIN dbo.Providers provider ON provider.Id=c.ProviderId
LEFT JOIN dbo.Users u ON u.Id=provider.UserId
OUTER APPLY (
 SELECT TOP (1) a.FirstName,a.LastName FROM dbo.ProviderOnboardingApplications a
 WHERE a.Kind='Provider' AND a.Status='Approved' AND a.UserId=provider.UserId
  AND (a.ProviderId=provider.Id OR a.ProviderId IS NULL)
 ORDER BY COALESCE(a.ReviewedAt,a.UpdatedAt) DESC,a.Id DESC
) approved
ORDER BY c.RowKey;
