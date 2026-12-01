-- Catalog images may be shared by all sellers. Image attribution must not disable offers.
-- Preserve seller prices, discounts, quantities and manual activation exactly as stored.
DROP TRIGGER IF EXISTS dbo.TR_ProductItems_RequireStoreImage;
DROP TRIGGER IF EXISTS dbo.TR_ProductImageSuggestions_RefreshAvailability;
DROP TRIGGER IF EXISTS dbo.TR_MissingProducts_RefreshAvailability;
DROP TRIGGER IF EXISTS dbo.TR_Products_RefreshStoreImageAvailability;

DECLARE @ids nvarchar(max) = (
    SELECT STRING_AGG(CONVERT(nvarchar(max), ProductId), N',')
    FROM (SELECT DISTINCT ProductId FROM dbo.ProductItems WHERE Deleted = 0) products);
IF @ids IS NOT NULL
    EXEC dbo.UpdateProductPrice @FilterType = N'Product', @FilterIds = @ids;
