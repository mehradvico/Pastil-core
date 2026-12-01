-- Apply before deploying the API. Recalculates existing offers; no photos are attributed to other stores.
IF EXISTS (SELECT 1 FROM sys.configurations WHERE name = N'nested triggers' AND value_in_use = 0)
    THROW 51000, 'Store product image eligibility requires nested triggers to be enabled.', 1;
GO
CREATE OR ALTER VIEW dbo.StoreProductImages AS
    SELECT StoreId, ProductId FROM dbo.ProductImageSuggestions WHERE Status IN (0, 1)
    UNION
    SELECT StoreId, ProductId FROM dbo.MissingProducts
    WHERE Status = 2 AND ProductId IS NOT NULL AND PictureId IS NOT NULL
    UNION
    SELECT StoreId, Id AS ProductId FROM dbo.Products WHERE StoreId IS NOT NULL AND PictureId IS NOT NULL;
GO
CREATE OR ALTER TRIGGER dbo.TR_ProductItems_RequireStoreImage
ON dbo.ProductItems AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'dbo.TR_ProductItems_RequireStoreImage')) > 1 RETURN;
    IF NOT (UPDATE(SystemActive) OR UPDATE(StoreId) OR UPDATE(ProductId)) RETURN;
    -- Runs inside the existing price procedure, before it aggregates product prices.
    -- Only restrict availability; never override the existing price/stock/moderation rules.
    UPDATE item SET SystemActive = 0
    FROM dbo.ProductItems item JOIN inserted changed ON changed.Id = item.Id
    WHERE item.SystemActive = 1 AND NOT EXISTS (
        SELECT 1 FROM dbo.StoreProductImages image
        WHERE image.StoreId = item.StoreId AND image.ProductId = item.ProductId);
END;
GO
CREATE OR ALTER TRIGGER dbo.TR_ProductImageSuggestions_RefreshAvailability
ON dbo.ProductImageSuggestions AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'dbo.TR_ProductImageSuggestions_RefreshAvailability')) > 1 RETURN;
    DECLARE @ids nvarchar(max) = (
        SELECT STRING_AGG(CONVERT(nvarchar(max), ProductId), N',')
        FROM (SELECT ProductId FROM inserted WHERE ProductId IS NOT NULL
              UNION SELECT ProductId FROM deleted WHERE ProductId IS NOT NULL) changed);
    IF @ids IS NOT NULL
        EXEC dbo.UpdateProductItemDiscount @FilterType = N'Product', @FilterIds = @ids;
END;
GO
CREATE OR ALTER TRIGGER dbo.TR_MissingProducts_RefreshAvailability
ON dbo.MissingProducts AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'dbo.TR_MissingProducts_RefreshAvailability')) > 1 RETURN;
    DECLARE @ids nvarchar(max) = (
        SELECT STRING_AGG(CONVERT(nvarchar(max), ProductId), N',')
        FROM (SELECT ProductId FROM inserted WHERE ProductId IS NOT NULL
              UNION SELECT ProductId FROM deleted WHERE ProductId IS NOT NULL) changed);
    IF @ids IS NOT NULL
        EXEC dbo.UpdateProductItemDiscount @FilterType = N'Product', @FilterIds = @ids;
END;
GO
CREATE OR ALTER TRIGGER dbo.TR_Products_RefreshStoreImageAvailability
ON dbo.Products AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT (UPDATE(PictureId) OR UPDATE(StoreId)) RETURN;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'dbo.TR_Products_RefreshStoreImageAvailability')) > 1 RETURN;
    DECLARE @ids nvarchar(max) = (
        SELECT STRING_AGG(CONVERT(nvarchar(max), i.Id), N',')
        FROM inserted i JOIN deleted d ON d.Id = i.Id
        WHERE ISNULL(i.PictureId, 0) <> ISNULL(d.PictureId, 0)
           OR ISNULL(i.StoreId, 0) <> ISNULL(d.StoreId, 0));
    IF @ids IS NOT NULL
        EXEC dbo.UpdateProductItemDiscount @FilterType = N'Product', @FilterIds = @ids;
END;
GO
DECLARE @ids nvarchar(max) = (
    SELECT STRING_AGG(CONVERT(nvarchar(max), ProductId), N',')
    FROM (SELECT DISTINCT ProductId FROM dbo.ProductItems WHERE Deleted = 0) products);
IF @ids IS NOT NULL
    EXEC dbo.UpdateProductItemDiscount @FilterType = N'Product', @FilterIds = @ids;
