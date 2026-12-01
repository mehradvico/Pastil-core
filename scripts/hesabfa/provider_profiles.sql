SET NOCOUNT ON;
WITH Businesses AS (
    SELECT ProviderId,Name,Phone,Email,Address AddressValue,CityId FROM dbo.Stores WHERE Deleted=0
    UNION ALL SELECT ProviderId,Name,Phone,NULL,AddressValue,CityId FROM dbo.Clinics WHERE Deleted=0
    UNION ALL SELECT ProviderId,Name,Phone,NULL,AddressValue,CityId FROM dbo.Groomers WHERE Deleted=0
    UNION ALL SELECT ProviderId,Name,Phone,NULL,AddressValue,CityId FROM dbo.Coaches WHERE Deleted=0
    UNION ALL SELECT ProviderId,Name,NULL,NULL,AddressValue,CityId FROM dbo.Pansions WHERE Deleted=0
    UNION ALL SELECT ProviderId,Name,NULL,NULL,AddressValue,CityId FROM dbo.Schools WHERE Deleted=0
)
SELECT p.Id ProviderId,p.UserId,p.Active,p.Approved,
LTRIM(RTRIM(CONCAT(u.FirstName,N' ',u.LastName))) Name,
u.FirstName,u.LastName,u.Mobile,u.Email,u.NaturalCode,
a.FirstName ApprovedFirstName,a.LastName ApprovedLastName,a.NationalCode ApprovedNationalCode,
a.ApplicantType,a.CompanyName,a.CompanyNationalId,a.BusinessName,a.BusinessAddress,a.BusinessPhone,
a.CardNumber ApprovedCardNumber,a.Iban ApprovedIban,
(SELECT card.CardNumber,card.ShebaNumber Iban,card.CardHolderName Holder,bank.BankName
 FROM dbo.UserBankCards card LEFT JOIN dbo.BankCards bank ON bank.Id=card.BankCardId
 WHERE card.UserId=p.UserId AND card.Approved=1 AND card.Deleted=0 ORDER BY card.Id FOR JSON PATH) CardsJson,
a.City ApprovedCity,loc.State ApprovedState,loc.Country ApprovedCountry,
(SELECT b.Name,b.Phone,b.Email,b.AddressValue Address,c.Name City,s.Name State,country.Name Country
 FROM Businesses b
 LEFT JOIN dbo.Cities c ON c.Id=b.CityId
 LEFT JOIN dbo.States s ON s.Id=c.StateId
 LEFT JOIN dbo.Countries country ON country.Id=s.CountryId
 WHERE b.ProviderId=p.Id FOR JSON PATH) BusinessesJson
FROM dbo.Providers p
LEFT JOIN dbo.Users u ON u.Id=p.UserId
OUTER APPLY (
    SELECT TOP (1) a.* FROM dbo.ProviderOnboardingApplications a
    WHERE a.Kind='Provider' AND a.Status='Approved' AND a.UserId=p.UserId
      AND (a.ProviderId=p.Id OR a.ProviderId IS NULL)
    ORDER BY COALESCE(a.ReviewedAt,a.UpdatedAt) DESC,a.Id DESC
) a
OUTER APPLY (
    SELECT s.Name State,country.Name Country FROM dbo.Cities c
    LEFT JOIN dbo.States s ON s.Id=c.StateId
    LEFT JOIN dbo.Countries country ON country.Id=s.CountryId
    WHERE c.Name=a.City AND 1=(SELECT COUNT(*) FROM dbo.Cities sameName WHERE sameName.Name=a.City)
) loc
WHERE p.Deleted=0 ORDER BY p.Id;
