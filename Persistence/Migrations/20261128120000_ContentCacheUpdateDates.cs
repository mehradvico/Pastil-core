using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261128120000_ContentCacheUpdateDates")]
    public partial class ContentCacheUpdateDates : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // EF may attach and UPDATE an entire graph even when only a visit count changed.
            // Compare persisted values so unchanged related rows retain their cache revisions.
            // Binary string comparisons preserve case, accents and trailing whitespace.
            // Spatial values compare both SRID and binary coordinates.
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Banners", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Banners_CacheUpdateDate]
ON [dbo].[Banners] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Banners_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Banners] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[CategoryId], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[Picture2Id], changed.[PictureId], changed.[Priority], changed.[ShowToApp], changed.[ShowToSite], CONVERT(varbinary(max), changed.[Slug]), CONVERT(varbinary(max), changed.[Summary]), CONVERT(varbinary(max), changed.[Url])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[CategoryId], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[Picture2Id], previous.[PictureId], previous.[Priority], previous.[ShowToApp], previous.[ShowToSite], CONVERT(varbinary(max), previous.[Slug]), CONVERT(varbinary(max), previous.[Summary]), CONVERT(varbinary(max), previous.[Url])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "BaseDetails", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_BaseDetails_CacheUpdateDate]
ON [dbo].[BaseDetails] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_BaseDetails_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[BaseDetails] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[AddressValue]), CONVERT(varbinary(max), changed.[ClickUserGuid]), CONVERT(varbinary(max), changed.[Description]), CONVERT(varbinary(max), changed.[Fax]), CONVERT(varbinary(max), changed.[Label]), changed.[Location].STSrid, changed.[Location].STAsBinary(), CONVERT(varbinary(max), changed.[Mobile]), CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[Phone]), CONVERT(varbinary(max), changed.[PostalCode]), CONVERT(varbinary(max), changed.[Summary])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[AddressValue]), CONVERT(varbinary(max), previous.[ClickUserGuid]), CONVERT(varbinary(max), previous.[Description]), CONVERT(varbinary(max), previous.[Fax]), CONVERT(varbinary(max), previous.[Label]), previous.[Location].STSrid, previous.[Location].STAsBinary(), CONVERT(varbinary(max), previous.[Mobile]), CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[Phone]), CONVERT(varbinary(max), previous.[PostalCode]), CONVERT(varbinary(max), previous.[Summary])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Details", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Details_CacheUpdateDate]
ON [dbo].[Details] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Details_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Details] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[CategoryId], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Title]), changed.[TypeId], CONVERT(varbinary(max), changed.[UiLabel]), CONVERT(varbinary(max), changed.[Value])
        EXCEPT
        SELECT previous.[Id], previous.[CategoryId], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Title]), previous.[TypeId], CONVERT(varbinary(max), previous.[UiLabel]), CONVERT(varbinary(max), previous.[Value])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "StaticPages", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_StaticPages_CacheUpdateDate]
ON [dbo].[StaticPages] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_StaticPages_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[StaticPages] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[Description]), CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), CONVERT(varbinary(max), changed.[Summary])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[Description]), CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), CONVERT(varbinary(max), previous.[Summary])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Galleries", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Galleries_CacheUpdateDate]
ON [dbo].[Galleries] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Galleries_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Galleries] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[CategoryId], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[Priority], CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), CONVERT(varbinary(max), changed.[Slug]), CONVERT(varbinary(max), changed.[Summary])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[CategoryId], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[Priority], CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), CONVERT(varbinary(max), previous.[Slug]), CONVERT(varbinary(max), previous.[Summary])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "GalleryItems", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_GalleryItems_CacheUpdateDate]
ON [dbo].[GalleryItems] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_GalleryItems_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[GalleryItems] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], CONVERT(varbinary(max), changed.[Description]), changed.[GalleryId], CONVERT(varbinary(max), changed.[Link]), CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[Priority], CONVERT(varbinary(max), changed.[Summary])
        EXCEPT
        SELECT previous.[Id], previous.[Active], CONVERT(varbinary(max), previous.[Description]), previous.[GalleryId], CONVERT(varbinary(max), previous.[Link]), CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[Priority], CONVERT(varbinary(max), previous.[Summary])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "StoryGroups", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_StoryGroups_CacheUpdateDate]
ON [dbo].[StoryGroups] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_StoryGroups_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[StoryGroups] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[Priority]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[Priority]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "StoryItems", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_StoryItems_CacheUpdateDate]
ON [dbo].[StoryItems] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_StoryItems_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[StoryItems] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[CreateDate], changed.[DayCount], changed.[Deleted], changed.[ExpireDate], changed.[FileId], changed.[LikeCount], changed.[PansionId], changed.[PictureId], changed.[Priority], changed.[StoreId], changed.[StoryGroupId], CONVERT(varbinary(max), changed.[Url]), changed.[ClinicId], changed.[CoachId], changed.[GroomerId], changed.[SchoolId], changed.[ProviderId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[CreateDate], previous.[DayCount], previous.[Deleted], previous.[ExpireDate], previous.[FileId], previous.[LikeCount], previous.[PansionId], previous.[PictureId], previous.[Priority], previous.[StoreId], previous.[StoryGroupId], CONVERT(varbinary(max), previous.[Url]), previous.[ClinicId], previous.[CoachId], previous.[GroomerId], previous.[SchoolId], previous.[ProviderId]
    );
END");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "Categories", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()", oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: false);
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Categories_CacheUpdateDate]
ON [dbo].[Categories] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Categories_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Categories] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[IconId], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[ParentId], changed.[PictureId], changed.[Priority], CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), CONVERT(varbinary(max), changed.[Slug]), changed.[SlugScopeParentId], CONVERT(varbinary(max), changed.[Summary])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[IconId], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[ParentId], previous.[PictureId], previous.[Priority], CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), CONVERT(varbinary(max), previous.[Slug]), previous.[SlugScopeParentId], CONVERT(varbinary(max), previous.[Summary])
    );
END");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "Brands", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()", oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: false);
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Brands_CacheUpdateDate]
ON [dbo].[Brands] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Brands_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Brands] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[CreateDate], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[IconId], CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[Priority], CONVERT(varbinary(max), changed.[SecondName]), CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), CONVERT(varbinary(max), changed.[Slug]), CONVERT(varbinary(max), changed.[Summary])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[CreateDate], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[IconId], CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[Priority], CONVERT(varbinary(max), previous.[SecondName]), CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), CONVERT(varbinary(max), previous.[Slug]), CONVERT(varbinary(max), previous.[Summary])
    );
END");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "Posts", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()", oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: false);
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Posts_CacheUpdateDate]
ON [dbo].[Posts] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Posts_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Posts] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[AdminConfirm], changed.[AdminId], changed.[CategoryId], changed.[CommentCount], changed.[CreateDate], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[Edited], changed.[IsOld], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[ParentId], changed.[PictureId], CONVERT(varbinary(max), changed.[PictureUrl]), changed.[PublishDate], CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), CONVERT(varbinary(max), changed.[Slug]), CONVERT(varbinary(max), changed.[SubNews]), CONVERT(varbinary(max), changed.[Subject]), CONVERT(varbinary(max), changed.[Summary]), changed.[UserId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[AdminConfirm], previous.[AdminId], previous.[CategoryId], previous.[CommentCount], previous.[CreateDate], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[Edited], previous.[IsOld], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[ParentId], previous.[PictureId], CONVERT(varbinary(max), previous.[PictureUrl]), previous.[PublishDate], CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), CONVERT(varbinary(max), previous.[Slug]), CONVERT(varbinary(max), previous.[SubNews]), CONVERT(varbinary(max), previous.[Subject]), CONVERT(varbinary(max), previous.[Summary]), previous.[UserId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "PostFiles", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_PostFiles_CacheUpdateDate]
ON [dbo].[PostFiles] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_PostFiles_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[PostFiles] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[FileId], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[PostId]
        EXCEPT
        SELECT previous.[Id], previous.[FileId], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[PostId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "PostPictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_PostPictures_CacheUpdateDate]
ON [dbo].[PostPictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_PostPictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[PostPictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[PostId]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[PostId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Features", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Features_CacheUpdateDate]
ON [dbo].[Features] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Features_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Features] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], changed.[Hide], changed.[InSearch], changed.[IsGroup], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[Priority], CONVERT(varbinary(max), changed.[Slug]), changed.[TypeId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], previous.[Hide], previous.[InSearch], previous.[IsGroup], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[Priority], CONVERT(varbinary(max), previous.[Slug]), previous.[TypeId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "FeatureItems", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_FeatureItems_CacheUpdateDate]
ON [dbo].[FeatureItems] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_FeatureItems_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[FeatureItems] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], changed.[FeatureId], CONVERT(varbinary(max), changed.[Name]), changed.[Priority]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], previous.[FeatureId], CONVERT(varbinary(max), previous.[Name]), previous.[Priority]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Pets", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Pets_CacheUpdateDate]
ON [dbo].[Pets] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Pets_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Pets] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[Priority], CONVERT(varbinary(max), changed.[Slug])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[Priority], CONVERT(varbinary(max), previous.[Slug])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "PetBreeds", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_PetBreeds_CacheUpdateDate]
ON [dbo].[PetBreeds] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_PetBreeds_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[PetBreeds] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[PetId], changed.[PictureId], changed.[Priority], CONVERT(varbinary(max), changed.[Slug])
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[PetId], previous.[PictureId], previous.[Priority], CONVERT(varbinary(max), previous.[Slug])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "PetBreedCharacteristics", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_PetBreedCharacteristics_CacheUpdateDate]
ON [dbo].[PetBreedCharacteristics] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_PetBreedCharacteristics_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[PetBreedCharacteristics] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], changed.[IsPositive], CONVERT(varbinary(max), changed.[Name]), changed.[PetBreedId], changed.[Priority]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], previous.[IsPositive], CONVERT(varbinary(max), previous.[Name]), previous.[PetBreedId], previous.[Priority]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Codes", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Codes_CacheUpdateDate]
ON [dbo].[Codes] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Codes_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Codes] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[CodeGroupId], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[Priority], CONVERT(varbinary(max), changed.[Value])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[CodeGroupId], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[Priority], CONVERT(varbinary(max), previous.[Value])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "CodeGroups", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_CodeGroups_CacheUpdateDate]
ON [dbo].[CodeGroups] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_CodeGroups_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[CodeGroups] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "WeekDays", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_WeekDays_CacheUpdateDate]
ON [dbo].[WeekDays] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_WeekDays_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[WeekDays] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[Number]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[Number]
    );
END");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "Products", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()", oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: false);
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Products_CacheUpdateDate]
ON [dbo].[Products] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Products_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Products] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], CONVERT(varbinary(max), changed.[AdminDescription]), changed.[BasePrice], changed.[BrandId], changed.[CategoryId], CONVERT(varbinary(max), changed.[CodeValue]), changed.[CreateDate], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[DiscountEndDate], changed.[DiscountGroupId], changed.[DiscountPercent], changed.[Location].STSrid, changed.[Location].STAsBinary(), CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[Price], CONVERT(varbinary(max), changed.[ProductLabel]), changed.[RateAvg], changed.[RateCount], CONVERT(varbinary(max), changed.[SecondName]), changed.[SellCount], changed.[SellLimitCount], CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), changed.[ShippingHeightCm], changed.[ShippingLengthCm], changed.[ShippingWeightGrams], changed.[ShippingWidthCm], CONVERT(varbinary(max), changed.[Slug]), changed.[StatusId], changed.[StoreId], CONVERT(varbinary(max), changed.[Summary]), changed.[TypeId], changed.[UserId], changed.[Variety2Id], changed.[VarietyId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], CONVERT(varbinary(max), previous.[AdminDescription]), previous.[BasePrice], previous.[BrandId], previous.[CategoryId], CONVERT(varbinary(max), previous.[CodeValue]), previous.[CreateDate], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[DiscountEndDate], previous.[DiscountGroupId], previous.[DiscountPercent], previous.[Location].STSrid, previous.[Location].STAsBinary(), CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[Price], CONVERT(varbinary(max), previous.[ProductLabel]), previous.[RateAvg], previous.[RateCount], CONVERT(varbinary(max), previous.[SecondName]), previous.[SellCount], previous.[SellLimitCount], CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), previous.[ShippingHeightCm], previous.[ShippingLengthCm], previous.[ShippingWeightGrams], previous.[ShippingWidthCm], CONVERT(varbinary(max), previous.[Slug]), previous.[StatusId], previous.[StoreId], CONVERT(varbinary(max), previous.[Summary]), previous.[TypeId], previous.[UserId], previous.[Variety2Id], previous.[VarietyId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ProductItems", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ProductItems_CacheUpdateDate]
ON [dbo].[ProductItems] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ProductItems_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ProductItems] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[BasePrice], CONVERT(varbinary(max), changed.[ConditionDescription]), changed.[ConditionStatus], changed.[Deleted], changed.[DiscountEndDate], changed.[DiscountGroupId], changed.[DiscountPercent], changed.[ExpiryRange], changed.[PastilDiscountAmount], changed.[PastilDiscountPercent], changed.[Price], changed.[ProductId], changed.[Quantity], changed.[StoreId], changed.[SystemActive], changed.[VarietyItem2Id], changed.[VarietyItemId], CONVERT(varbinary(max), changed.[Warranty])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[BasePrice], CONVERT(varbinary(max), previous.[ConditionDescription]), previous.[ConditionStatus], previous.[Deleted], previous.[DiscountEndDate], previous.[DiscountGroupId], previous.[DiscountPercent], previous.[ExpiryRange], previous.[PastilDiscountAmount], previous.[PastilDiscountPercent], previous.[Price], previous.[ProductId], previous.[Quantity], previous.[StoreId], previous.[SystemActive], previous.[VarietyItem2Id], previous.[VarietyItemId], CONVERT(varbinary(max), previous.[Warranty])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ProductPictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ProductPictures_CacheUpdateDate]
ON [dbo].[ProductPictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ProductPictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ProductPictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[Label]), changed.[PictureId], changed.[ProductId]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[Label]), previous.[PictureId], previous.[ProductId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ProductFiles", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ProductFiles_CacheUpdateDate]
ON [dbo].[ProductFiles] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ProductFiles_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ProductFiles] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], changed.[FileId], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[ParentId], changed.[Priority], changed.[ProductId], changed.[Protected]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], previous.[FileId], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[ParentId], previous.[Priority], previous.[ProductId], previous.[Protected]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ProductFeatureValues", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ProductFeatureValues_CacheUpdateDate]
ON [dbo].[ProductFeatureValues] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ProductFeatureValues_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ProductFeatureValues] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[FeatureId], changed.[FeatureItemId], CONVERT(varbinary(max), changed.[Name]), changed.[ProductId]
        EXCEPT
        SELECT previous.[Id], previous.[FeatureId], previous.[FeatureItemId], CONVERT(varbinary(max), previous.[Name]), previous.[ProductId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Varieties", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Varieties_CacheUpdateDate]
ON [dbo].[Varieties] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Varieties_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Varieties] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[CategoryId], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[InSearch], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[Priority]
        EXCEPT
        SELECT previous.[Id], previous.[CategoryId], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[InSearch], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[Priority]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "VarietyItems", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_VarietyItems_CacheUpdateDate]
ON [dbo].[VarietyItems] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_VarietyItems_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[VarietyItems] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[VarietyId]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[VarietyId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Stores", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Stores_CacheUpdateDate]
ON [dbo].[Stores] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Stores_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Stores] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], CONVERT(varbinary(max), changed.[Address]), CONVERT(varbinary(max), changed.[ApprovalValue]), changed.[Approved], changed.[CityId], changed.[CommentCount], changed.[CommissionPercent], changed.[CreateDate], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), CONVERT(varbinary(max), changed.[Email]), changed.[ExpressShippingEnabled], changed.[IconId], changed.[Location].STSrid, changed.[Location].STAsBinary(), changed.[MaxDiscountPercent], changed.[MaxPreparationMinutes], CONVERT(varbinary(max), changed.[Mobile]), CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[Phone]), changed.[PictureId], changed.[ProviderId], changed.[RateAvg], changed.[RateCount], CONVERT(varbinary(max), changed.[ReferralCode]), CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), changed.[ShowToSite], CONVERT(varbinary(max), changed.[Summary]), changed.[TypeId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], CONVERT(varbinary(max), previous.[Address]), CONVERT(varbinary(max), previous.[ApprovalValue]), previous.[Approved], previous.[CityId], previous.[CommentCount], previous.[CommissionPercent], previous.[CreateDate], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), CONVERT(varbinary(max), previous.[Email]), previous.[ExpressShippingEnabled], previous.[IconId], previous.[Location].STSrid, previous.[Location].STAsBinary(), previous.[MaxDiscountPercent], previous.[MaxPreparationMinutes], CONVERT(varbinary(max), previous.[Mobile]), CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[Phone]), previous.[PictureId], previous.[ProviderId], previous.[RateAvg], previous.[RateCount], CONVERT(varbinary(max), previous.[ReferralCode]), CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), previous.[ShowToSite], CONVERT(varbinary(max), previous.[Summary]), previous.[TypeId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Assistances", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Assistances_CacheUpdateDate]
ON [dbo].[Assistances] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Assistances_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Assistances] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[AssistanceGroupId], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[IsGrooming], changed.[IsPersonal], CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[ProviderRoleId], changed.[ShowToSite], CONVERT(varbinary(max), changed.[Summary])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[AssistanceGroupId], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[IsGrooming], previous.[IsPersonal], CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[ProviderRoleId], previous.[ShowToSite], CONVERT(varbinary(max), previous.[Summary])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "AssistanceGroups", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_AssistanceGroups_CacheUpdateDate]
ON [dbo].[AssistanceGroups] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_AssistanceGroups_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[AssistanceGroups] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], CONVERT(varbinary(max), changed.[Name]), changed.[Priority]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], CONVERT(varbinary(max), previous.[Name]), previous.[Priority]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "AssistanceQuestionnaires", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_AssistanceQuestionnaires_CacheUpdateDate]
ON [dbo].[AssistanceQuestionnaires] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_AssistanceQuestionnaires_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[AssistanceQuestionnaires] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[AssistanceId], changed.[Deleted], CONVERT(varbinary(max), changed.[Name]), changed.[Priority]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[AssistanceId], previous.[Deleted], CONVERT(varbinary(max), previous.[Name]), previous.[Priority]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Expertises", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Expertises_CacheUpdateDate]
ON [dbo].[Expertises] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Expertises_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Expertises] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], CONVERT(varbinary(max), changed.[Name]), changed.[Priority], changed.[ProviderRoleId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], CONVERT(varbinary(max), previous.[Name]), previous.[Priority], previous.[ProviderRoleId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Clinics", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Clinics_CacheUpdateDate]
ON [dbo].[Clinics] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Clinics_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Clinics] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], CONVERT(varbinary(max), changed.[AddressValue]), changed.[Approved], changed.[BackgroundPictureId], changed.[CityId], changed.[CommentCount], changed.[CommissionPercent], changed.[CreateDate], changed.[DeleteDate], changed.[Deleted], changed.[DeletedByUserId], CONVERT(varbinary(max), changed.[Description]), changed.[EstablishedYear], changed.[GoldAccountDate], changed.[HasCamera], changed.[HasParking], changed.[HasWaitingRoom], changed.[IconId], CONVERT(varbinary(max), changed.[InstagramUrl]), changed.[LicenseApproved], CONVERT(varbinary(max), changed.[LicenseNumber]), changed.[Location].STSrid, changed.[Location].STAsBinary(), changed.[MaxConcurrentPets], CONVERT(varbinary(max), changed.[Name]), changed.[NeighborhoodId], changed.[OwnerId], CONVERT(varbinary(max), changed.[Phone]), changed.[PictureId], changed.[ProviderId], changed.[RateAvg], changed.[RateCount], CONVERT(varbinary(max), changed.[ReferralCode]), CONVERT(varbinary(max), changed.[Regulations]), CONVERT(varbinary(max), changed.[SearchKey]), CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), changed.[ServiceAtHome], changed.[ServiceInPerson], changed.[ServiceOnline], changed.[ShowToSite], changed.[SilverAccountDate], changed.[StaffCount], changed.[StateId], changed.[Suggested], CONVERT(varbinary(max), changed.[Summary]), CONVERT(varbinary(max), changed.[WebsiteUrl])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], CONVERT(varbinary(max), previous.[AddressValue]), previous.[Approved], previous.[BackgroundPictureId], previous.[CityId], previous.[CommentCount], previous.[CommissionPercent], previous.[CreateDate], previous.[DeleteDate], previous.[Deleted], previous.[DeletedByUserId], CONVERT(varbinary(max), previous.[Description]), previous.[EstablishedYear], previous.[GoldAccountDate], previous.[HasCamera], previous.[HasParking], previous.[HasWaitingRoom], previous.[IconId], CONVERT(varbinary(max), previous.[InstagramUrl]), previous.[LicenseApproved], CONVERT(varbinary(max), previous.[LicenseNumber]), previous.[Location].STSrid, previous.[Location].STAsBinary(), previous.[MaxConcurrentPets], CONVERT(varbinary(max), previous.[Name]), previous.[NeighborhoodId], previous.[OwnerId], CONVERT(varbinary(max), previous.[Phone]), previous.[PictureId], previous.[ProviderId], previous.[RateAvg], previous.[RateCount], CONVERT(varbinary(max), previous.[ReferralCode]), CONVERT(varbinary(max), previous.[Regulations]), CONVERT(varbinary(max), previous.[SearchKey]), CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), previous.[ServiceAtHome], previous.[ServiceInPerson], previous.[ServiceOnline], previous.[ShowToSite], previous.[SilverAccountDate], previous.[StaffCount], previous.[StateId], previous.[Suggested], CONVERT(varbinary(max), previous.[Summary]), CONVERT(varbinary(max), previous.[WebsiteUrl])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ClinicTypes", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ClinicTypes_CacheUpdateDate]
ON [dbo].[ClinicTypes] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ClinicTypes_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ClinicTypes] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[ClinicId], changed.[Deleted], changed.[TypeId]
        EXCEPT
        SELECT previous.[Id], previous.[ClinicId], previous.[Deleted], previous.[TypeId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ClinicServices", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ClinicServices_CacheUpdateDate]
ON [dbo].[ClinicServices] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ClinicServices_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ClinicServices] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], changed.[Approved], changed.[AssistanceId], changed.[ClinicId], changed.[CommissionPercent], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[DurationMinutes]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], previous.[Approved], previous.[AssistanceId], previous.[ClinicId], previous.[CommissionPercent], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[DurationMinutes]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ClinicServicePackages", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ClinicServicePackages_CacheUpdateDate]
ON [dbo].[ClinicServicePackages] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ClinicServicePackages_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ClinicServicePackages] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], changed.[ClinicServiceId], changed.[Deleted], CONVERT(varbinary(max), changed.[Discription]), CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[PetSize]), changed.[PictureId], changed.[PrePaymentPrice], changed.[Price]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], previous.[ClinicServiceId], previous.[Deleted], CONVERT(varbinary(max), previous.[Discription]), CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[PetSize]), previous.[PictureId], previous.[PrePaymentPrice], previous.[Price]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ClinicServicePackagePictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ClinicServicePackagePictures_CacheUpdateDate]
ON [dbo].[ClinicServicePackagePictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ClinicServicePackagePictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ClinicServicePackagePictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[ClinicServicePackageId], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), changed.[PictureId]
        EXCEPT
        SELECT previous.[Id], previous.[ClinicServicePackageId], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), previous.[PictureId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ClinicPictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ClinicPictures_CacheUpdateDate]
ON [dbo].[ClinicPictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ClinicPictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ClinicPictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[ClinicId], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), changed.[PictureId]
        EXCEPT
        SELECT previous.[Id], previous.[ClinicId], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), previous.[PictureId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Coaches", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Coaches_CacheUpdateDate]
ON [dbo].[Coaches] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Coaches_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Coaches] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], CONVERT(varbinary(max), changed.[AddressValue]), changed.[Approved], changed.[BackgroundPictureId], changed.[BoardingCapacity], changed.[CityId], changed.[CommentCount], changed.[CommissionPercent], changed.[CreateDate], changed.[DeleteDate], changed.[Deleted], changed.[DeletedByUserId], CONVERT(varbinary(max), changed.[Description]), changed.[EstablishedYear], changed.[GoldAccountDate], changed.[HasCamera], changed.[HasParking], changed.[HasWaitingRoom], changed.[IconId], CONVERT(varbinary(max), changed.[InstagramUrl]), changed.[LicenseApproved], CONVERT(varbinary(max), changed.[LicenseNumber]), changed.[Location].STSrid, changed.[Location].STAsBinary(), changed.[MaxConcurrentPets], CONVERT(varbinary(max), changed.[Name]), changed.[NeighborhoodId], changed.[OwnerId], CONVERT(varbinary(max), changed.[Phone]), changed.[PictureId], changed.[ProviderId], changed.[RateAvg], changed.[RateCount], CONVERT(varbinary(max), changed.[ReferralCode]), CONVERT(varbinary(max), changed.[Regulations]), CONVERT(varbinary(max), changed.[SearchKey]), CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), changed.[ServiceAtHome], changed.[ServiceInPerson], changed.[ServiceOnline], changed.[ShowToSite], changed.[SilverAccountDate], changed.[StaffCount], changed.[StateId], changed.[Suggested], CONVERT(varbinary(max), changed.[Summary]), CONVERT(varbinary(max), changed.[WebsiteUrl])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], CONVERT(varbinary(max), previous.[AddressValue]), previous.[Approved], previous.[BackgroundPictureId], previous.[BoardingCapacity], previous.[CityId], previous.[CommentCount], previous.[CommissionPercent], previous.[CreateDate], previous.[DeleteDate], previous.[Deleted], previous.[DeletedByUserId], CONVERT(varbinary(max), previous.[Description]), previous.[EstablishedYear], previous.[GoldAccountDate], previous.[HasCamera], previous.[HasParking], previous.[HasWaitingRoom], previous.[IconId], CONVERT(varbinary(max), previous.[InstagramUrl]), previous.[LicenseApproved], CONVERT(varbinary(max), previous.[LicenseNumber]), previous.[Location].STSrid, previous.[Location].STAsBinary(), previous.[MaxConcurrentPets], CONVERT(varbinary(max), previous.[Name]), previous.[NeighborhoodId], previous.[OwnerId], CONVERT(varbinary(max), previous.[Phone]), previous.[PictureId], previous.[ProviderId], previous.[RateAvg], previous.[RateCount], CONVERT(varbinary(max), previous.[ReferralCode]), CONVERT(varbinary(max), previous.[Regulations]), CONVERT(varbinary(max), previous.[SearchKey]), CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), previous.[ServiceAtHome], previous.[ServiceInPerson], previous.[ServiceOnline], previous.[ShowToSite], previous.[SilverAccountDate], previous.[StaffCount], previous.[StateId], previous.[Suggested], CONVERT(varbinary(max), previous.[Summary]), CONVERT(varbinary(max), previous.[WebsiteUrl])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "CoachServices", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_CoachServices_CacheUpdateDate]
ON [dbo].[CoachServices] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_CoachServices_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[CoachServices] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], changed.[Approved], changed.[AssistanceId], changed.[CoachId], changed.[CommissionPercent], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[DurationMinutes]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], previous.[Approved], previous.[AssistanceId], previous.[CoachId], previous.[CommissionPercent], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[DurationMinutes]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "CoachServicePackages", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_CoachServicePackages_CacheUpdateDate]
ON [dbo].[CoachServicePackages] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_CoachServicePackages_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[CoachServicePackages] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], changed.[CoachServiceId], changed.[Deleted], CONVERT(varbinary(max), changed.[Discription]), CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[PetSize]), changed.[PictureId], changed.[PrePaymentPrice], changed.[Price]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], previous.[CoachServiceId], previous.[Deleted], CONVERT(varbinary(max), previous.[Discription]), CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[PetSize]), previous.[PictureId], previous.[PrePaymentPrice], previous.[Price]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "CoachServicePackagePictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_CoachServicePackagePictures_CacheUpdateDate]
ON [dbo].[CoachServicePackagePictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_CoachServicePackagePictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[CoachServicePackagePictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[CoachServicePackageId], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), changed.[PictureId]
        EXCEPT
        SELECT previous.[Id], previous.[CoachServicePackageId], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), previous.[PictureId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "CoachPictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_CoachPictures_CacheUpdateDate]
ON [dbo].[CoachPictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_CoachPictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[CoachPictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[CoachId], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), changed.[PictureId]
        EXCEPT
        SELECT previous.[Id], previous.[CoachId], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), previous.[PictureId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Groomers", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Groomers_CacheUpdateDate]
ON [dbo].[Groomers] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Groomers_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Groomers] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], CONVERT(varbinary(max), changed.[AddressValue]), changed.[Approved], changed.[BackgroundPictureId], changed.[CityId], changed.[CommentCount], changed.[CommissionPercent], changed.[CreateDate], changed.[DeleteDate], changed.[Deleted], changed.[DeletedByUserId], CONVERT(varbinary(max), changed.[Description]), changed.[EstablishedYear], changed.[GoldAccountDate], changed.[HasCamera], changed.[HasParking], changed.[HasWaitingRoom], changed.[IconId], CONVERT(varbinary(max), changed.[InstagramUrl]), changed.[IsPersonal], changed.[LicenseApproved], CONVERT(varbinary(max), changed.[LicenseNumber]), changed.[Location].STSrid, changed.[Location].STAsBinary(), changed.[MaxConcurrentPets], CONVERT(varbinary(max), changed.[Name]), changed.[NeighborhoodId], changed.[OwnerId], CONVERT(varbinary(max), changed.[Phone]), changed.[PickupAvailable], changed.[PickupFee], changed.[PictureId], changed.[PortfolioCount], changed.[PortfolioLikeCount], changed.[ProviderId], changed.[RateAvg], changed.[RateCount], CONVERT(varbinary(max), changed.[ReferralCode]), CONVERT(varbinary(max), changed.[Regulations]), CONVERT(varbinary(max), changed.[SearchKey]), CONVERT(varbinary(max), changed.[SeoCanonical]), CONVERT(varbinary(max), changed.[SeoDescription]), CONVERT(varbinary(max), changed.[SeoH1]), CONVERT(varbinary(max), changed.[SeoMinDescription]), changed.[SeoNoFollow], changed.[SeoNoIndex], CONVERT(varbinary(max), changed.[SeoPictureAlt]), CONVERT(varbinary(max), changed.[SeoTitle]), CONVERT(varbinary(max), changed.[SeoUrlText]), changed.[ServiceAtHome], changed.[ServiceInSalon], changed.[ShowToSite], changed.[SilverAccountDate], changed.[StaffCount], changed.[StateId], changed.[Suggested], CONVERT(varbinary(max), changed.[Summary]), CONVERT(varbinary(max), changed.[WebsiteUrl])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], CONVERT(varbinary(max), previous.[AddressValue]), previous.[Approved], previous.[BackgroundPictureId], previous.[CityId], previous.[CommentCount], previous.[CommissionPercent], previous.[CreateDate], previous.[DeleteDate], previous.[Deleted], previous.[DeletedByUserId], CONVERT(varbinary(max), previous.[Description]), previous.[EstablishedYear], previous.[GoldAccountDate], previous.[HasCamera], previous.[HasParking], previous.[HasWaitingRoom], previous.[IconId], CONVERT(varbinary(max), previous.[InstagramUrl]), previous.[IsPersonal], previous.[LicenseApproved], CONVERT(varbinary(max), previous.[LicenseNumber]), previous.[Location].STSrid, previous.[Location].STAsBinary(), previous.[MaxConcurrentPets], CONVERT(varbinary(max), previous.[Name]), previous.[NeighborhoodId], previous.[OwnerId], CONVERT(varbinary(max), previous.[Phone]), previous.[PickupAvailable], previous.[PickupFee], previous.[PictureId], previous.[PortfolioCount], previous.[PortfolioLikeCount], previous.[ProviderId], previous.[RateAvg], previous.[RateCount], CONVERT(varbinary(max), previous.[ReferralCode]), CONVERT(varbinary(max), previous.[Regulations]), CONVERT(varbinary(max), previous.[SearchKey]), CONVERT(varbinary(max), previous.[SeoCanonical]), CONVERT(varbinary(max), previous.[SeoDescription]), CONVERT(varbinary(max), previous.[SeoH1]), CONVERT(varbinary(max), previous.[SeoMinDescription]), previous.[SeoNoFollow], previous.[SeoNoIndex], CONVERT(varbinary(max), previous.[SeoPictureAlt]), CONVERT(varbinary(max), previous.[SeoTitle]), CONVERT(varbinary(max), previous.[SeoUrlText]), previous.[ServiceAtHome], previous.[ServiceInSalon], previous.[ShowToSite], previous.[SilverAccountDate], previous.[StaffCount], previous.[StateId], previous.[Suggested], CONVERT(varbinary(max), previous.[Summary]), CONVERT(varbinary(max), previous.[WebsiteUrl])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "GroomerServices", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_GroomerServices_CacheUpdateDate]
ON [dbo].[GroomerServices] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_GroomerServices_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[GroomerServices] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], changed.[Approved], changed.[AssistanceId], changed.[CommissionPercent], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[DurationMinutes], changed.[GroomerId]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], previous.[Approved], previous.[AssistanceId], previous.[CommissionPercent], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[DurationMinutes], previous.[GroomerId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "GroomerServicePackages", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_GroomerServicePackages_CacheUpdateDate]
ON [dbo].[GroomerServicePackages] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_GroomerServicePackages_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[GroomerServicePackages] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ActivationValue]), changed.[Active], changed.[Deleted], CONVERT(varbinary(max), changed.[Discription]), changed.[GroomerServiceId], CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[PetSize]), changed.[PictureId], changed.[PrePaymentPrice], changed.[Price]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ActivationValue]), previous.[Active], previous.[Deleted], CONVERT(varbinary(max), previous.[Discription]), previous.[GroomerServiceId], CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[PetSize]), previous.[PictureId], previous.[PrePaymentPrice], previous.[Price]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "GroomerServicePackagePictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_GroomerServicePackagePictures_CacheUpdateDate]
ON [dbo].[GroomerServicePackagePictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_GroomerServicePackagePictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[GroomerServicePackagePictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], changed.[GroomerServicePackageId], CONVERT(varbinary(max), changed.[Label]), changed.[PictureId]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], previous.[GroomerServicePackageId], CONVERT(varbinary(max), previous.[Label]), previous.[PictureId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "GroomerPictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_GroomerPictures_CacheUpdateDate]
ON [dbo].[GroomerPictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_GroomerPictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[GroomerPictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], changed.[GroomerId], CONVERT(varbinary(max), changed.[Label]), changed.[PictureId]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], previous.[GroomerId], CONVERT(varbinary(max), previous.[Label]), previous.[PictureId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Pansions", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Pansions_CacheUpdateDate]
ON [dbo].[Pansions] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Pansions_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Pansions] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], CONVERT(varbinary(max), changed.[AddressValue]), CONVERT(varbinary(max), changed.[ApprovalValue]), changed.[Approve], changed.[CityId], CONVERT(varbinary(max), changed.[CloseHour]), changed.[CommentCount], changed.[CommissionPercent], changed.[DailyCommissionPercent], changed.[DeleteDate], changed.[Deleted], changed.[DeletedByUserId], CONVERT(varbinary(max), changed.[Discription]), changed.[HourlyCommissionPercent], changed.[IsDaycare], changed.[IsInfectious], changed.[Location].STSrid, changed.[Location].STAsBinary(), CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[OpenHour]), changed.[PansionPrice], changed.[PictureId], changed.[ProviderId], changed.[RateAvg], changed.[RateCount], CONVERT(varbinary(max), changed.[Regulations]), changed.[SchoolPrice], changed.[ShowToSite], changed.[StateId], changed.[Suggested]
        EXCEPT
        SELECT previous.[Id], previous.[Active], CONVERT(varbinary(max), previous.[AddressValue]), CONVERT(varbinary(max), previous.[ApprovalValue]), previous.[Approve], previous.[CityId], CONVERT(varbinary(max), previous.[CloseHour]), previous.[CommentCount], previous.[CommissionPercent], previous.[DailyCommissionPercent], previous.[DeleteDate], previous.[Deleted], previous.[DeletedByUserId], CONVERT(varbinary(max), previous.[Discription]), previous.[HourlyCommissionPercent], previous.[IsDaycare], previous.[IsInfectious], previous.[Location].STSrid, previous.[Location].STAsBinary(), CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[OpenHour]), previous.[PansionPrice], previous.[PictureId], previous.[ProviderId], previous.[RateAvg], previous.[RateCount], CONVERT(varbinary(max), previous.[Regulations]), previous.[SchoolPrice], previous.[ShowToSite], previous.[StateId], previous.[Suggested]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "PansionPictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_PansionPictures_CacheUpdateDate]
ON [dbo].[PansionPictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_PansionPictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[PansionPictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), changed.[PansionId], changed.[PictureId]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), previous.[PansionId], previous.[PictureId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Schools", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Schools_CacheUpdateDate]
ON [dbo].[Schools] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Schools_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Schools] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], CONVERT(varbinary(max), changed.[AddressValue]), CONVERT(varbinary(max), changed.[ApprovalValue]), changed.[Approve], changed.[CityId], changed.[CommentCount], changed.[CommissionPercent], changed.[DeleteDate], changed.[Deleted], changed.[DeletedByUserId], CONVERT(varbinary(max), changed.[Discription]), changed.[Location].STSrid, changed.[Location].STAsBinary(), CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[ProviderId], changed.[RateAvg], changed.[RateCount], CONVERT(varbinary(max), changed.[Regulations]), changed.[ShowToSite], changed.[StateId], changed.[Suggested]
        EXCEPT
        SELECT previous.[Id], previous.[Active], CONVERT(varbinary(max), previous.[AddressValue]), CONVERT(varbinary(max), previous.[ApprovalValue]), previous.[Approve], previous.[CityId], previous.[CommentCount], previous.[CommissionPercent], previous.[DeleteDate], previous.[Deleted], previous.[DeletedByUserId], CONVERT(varbinary(max), previous.[Discription]), previous.[Location].STSrid, previous.[Location].STAsBinary(), CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[ProviderId], previous.[RateAvg], previous.[RateCount], CONVERT(varbinary(max), previous.[Regulations]), previous.[ShowToSite], previous.[StateId], previous.[Suggested]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "SchoolCourses", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_SchoolCourses_CacheUpdateDate]
ON [dbo].[SchoolCourses] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_SchoolCourses_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[SchoolCourses] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Capacity], changed.[CertificateEnabled], changed.[CommissionPercent], changed.[CourseTypeId], changed.[Deleted], CONVERT(varbinary(max), changed.[Discription]), changed.[FullRefundHoursBeforeStart], changed.[LateCancelRefundPercent], changed.[LateEnrollmentMode], changed.[Level], CONVERT(varbinary(max), changed.[Name]), changed.[PetBreedId], changed.[PetId], changed.[PrerequisiteCourseId], changed.[Price], changed.[RateAvg], changed.[RateCount], changed.[SchoolId], changed.[SessionCount], changed.[SessionDurationMinutes]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Capacity], previous.[CertificateEnabled], previous.[CommissionPercent], previous.[CourseTypeId], previous.[Deleted], CONVERT(varbinary(max), previous.[Discription]), previous.[FullRefundHoursBeforeStart], previous.[LateCancelRefundPercent], previous.[LateEnrollmentMode], previous.[Level], CONVERT(varbinary(max), previous.[Name]), previous.[PetBreedId], previous.[PetId], previous.[PrerequisiteCourseId], previous.[Price], previous.[RateAvg], previous.[RateCount], previous.[SchoolId], previous.[SessionCount], previous.[SessionDurationMinutes]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "SchoolCourseSessions", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_SchoolCourseSessions_CacheUpdateDate]
ON [dbo].[SchoolCourseSessions] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_SchoolCourseSessions_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[SchoolCourseSessions] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[DayReminderPushSentDate], changed.[Deleted], CONVERT(varbinary(max), changed.[EndTime]), CONVERT(varbinary(max), changed.[MeetingUrl]), changed.[ReminderPushSentDate], changed.[SchoolCourseId], changed.[SessionDate], CONVERT(varbinary(max), changed.[StartTime]), changed.[StartingPushSentDate]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[DayReminderPushSentDate], previous.[Deleted], CONVERT(varbinary(max), previous.[EndTime]), CONVERT(varbinary(max), previous.[MeetingUrl]), previous.[ReminderPushSentDate], previous.[SchoolCourseId], previous.[SessionDate], CONVERT(varbinary(max), previous.[StartTime]), previous.[StartingPushSentDate]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "SchoolCourseVideos", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_SchoolCourseVideos_CacheUpdateDate]
ON [dbo].[SchoolCourseVideos] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_SchoolCourseVideos_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[SchoolCourseVideos] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], changed.[DurationSeconds], changed.[FileId], CONVERT(varbinary(max), changed.[Name]), changed.[SchoolCourseId], changed.[SortOrder]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], previous.[DurationSeconds], previous.[FileId], CONVERT(varbinary(max), previous.[Name]), previous.[SchoolCourseId], previous.[SortOrder]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "SchoolPictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_SchoolPictures_CacheUpdateDate]
ON [dbo].[SchoolPictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_SchoolPictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[SchoolPictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), changed.[PictureId], changed.[SchoolId]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), previous.[PictureId], previous.[SchoolId]
    );
END");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "ConsultationPackages", type: "datetime2", nullable: true, defaultValueSql: "SYSDATETIME()", oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: true);
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ConsultationPackages_CacheUpdateDate]
ON [dbo].[ConsultationPackages] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ConsultationPackages_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ConsultationPackages] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Approved], changed.[Bookable], changed.[ChannelId], changed.[ClinicId], changed.[CoachId], changed.[CommissionPercent], changed.[ProviderId], changed.[CreateDate], changed.[Deleted], CONVERT(varbinary(max), changed.[Description]), changed.[DurationMinutes], CONVERT(varbinary(max), changed.[Name]), changed.[PictureId], changed.[Price], changed.[SortOrder]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Approved], previous.[Bookable], previous.[ChannelId], previous.[ClinicId], previous.[CoachId], previous.[CommissionPercent], previous.[ProviderId], previous.[CreateDate], previous.[Deleted], CONVERT(varbinary(max), previous.[Description]), previous.[DurationMinutes], CONVERT(varbinary(max), previous.[Name]), previous.[PictureId], previous.[Price], previous.[SortOrder]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "SubscriptionPlans", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_SubscriptionPlans_CacheUpdateDate]
ON [dbo].[SubscriptionPlans] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_SubscriptionPlans_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[SubscriptionPlans] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], changed.[Level], CONVERT(varbinary(max), changed.[Name])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], previous.[Level], CONVERT(varbinary(max), previous.[Name])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ClinicServicePackageTypes", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ClinicServicePackageTypes_CacheUpdateDate]
ON [dbo].[ClinicServicePackageTypes] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ClinicServicePackageTypes_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ClinicServicePackageTypes] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[ClinicServicePackageId], changed.[Deleted], changed.[Mode], changed.[PrePaymentPrice], changed.[Price]
        EXCEPT
        SELECT previous.[Id], previous.[ClinicServicePackageId], previous.[Deleted], previous.[Mode], previous.[PrePaymentPrice], previous.[Price]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "CoachServicePackageTypes", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_CoachServicePackageTypes_CacheUpdateDate]
ON [dbo].[CoachServicePackageTypes] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_CoachServicePackageTypes_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[CoachServicePackageTypes] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[CoachServicePackageId], changed.[DailyPrice], changed.[Deleted], changed.[Mode], changed.[PrePaymentPrice], changed.[Price], changed.[SessionCount], changed.[StayDays]
        EXCEPT
        SELECT previous.[Id], previous.[CoachServicePackageId], previous.[DailyPrice], previous.[Deleted], previous.[Mode], previous.[PrePaymentPrice], previous.[Price], previous.[SessionCount], previous.[StayDays]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Providers", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Providers_CacheUpdateDate]
ON [dbo].[Providers] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Providers_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Providers] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Approved], changed.[ConsultationOnline], changed.[ConsultationOnlineExpiresAt], changed.[CreateDate], changed.[Deleted], CONVERT(varbinary(max), changed.[Note]), changed.[UserId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Approved], previous.[ConsultationOnline], previous.[ConsultationOnlineExpiresAt], previous.[CreateDate], previous.[Deleted], CONVERT(varbinary(max), previous.[Note]), previous.[UserId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ProviderRoles", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ProviderRoles_CacheUpdateDate]
ON [dbo].[ProviderRoles] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ProviderRoles_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ProviderRoles] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name])
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ClinicTimes", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ClinicTimes_CacheUpdateDate]
ON [dbo].[ClinicTimes] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ClinicTimes_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ClinicTimes] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Capacity], changed.[ClinicId], changed.[Deleted], CONVERT(varbinary(max), changed.[EndTime]), CONVERT(varbinary(max), changed.[StartTime]), changed.[WeekDayId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Capacity], previous.[ClinicId], previous.[Deleted], CONVERT(varbinary(max), previous.[EndTime]), CONVERT(varbinary(max), previous.[StartTime]), previous.[WeekDayId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "CoachTimes", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_CoachTimes_CacheUpdateDate]
ON [dbo].[CoachTimes] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_CoachTimes_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[CoachTimes] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Capacity], changed.[CoachId], changed.[Deleted], CONVERT(varbinary(max), changed.[EndTime]), CONVERT(varbinary(max), changed.[StartTime]), changed.[WeekDayId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Capacity], previous.[CoachId], previous.[Deleted], CONVERT(varbinary(max), previous.[EndTime]), CONVERT(varbinary(max), previous.[StartTime]), previous.[WeekDayId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "GroomerTimes", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_GroomerTimes_CacheUpdateDate]
ON [dbo].[GroomerTimes] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_GroomerTimes_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[GroomerTimes] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], changed.[Capacity], changed.[Deleted], CONVERT(varbinary(max), changed.[EndTime]), changed.[GroomerId], CONVERT(varbinary(max), changed.[StartTime]), changed.[WeekDayId]
        EXCEPT
        SELECT previous.[Id], previous.[Active], previous.[Capacity], previous.[Deleted], CONVERT(varbinary(max), previous.[EndTime]), previous.[GroomerId], CONVERT(varbinary(max), previous.[StartTime]), previous.[WeekDayId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ClinicZones", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ClinicZones_CacheUpdateDate]
ON [dbo].[ClinicZones] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ClinicZones_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ClinicZones] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[CityId], changed.[ClinicId], changed.[Deleted], changed.[NeighborhoodId], changed.[StateId]
        EXCEPT
        SELECT previous.[Id], previous.[CityId], previous.[ClinicId], previous.[Deleted], previous.[NeighborhoodId], previous.[StateId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "CoachZones", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_CoachZones_CacheUpdateDate]
ON [dbo].[CoachZones] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_CoachZones_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[CoachZones] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[CityId], changed.[CoachId], changed.[Deleted], changed.[NeighborhoodId], changed.[StateId]
        EXCEPT
        SELECT previous.[Id], previous.[CityId], previous.[CoachId], previous.[Deleted], previous.[NeighborhoodId], previous.[StateId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "GroomerZones", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_GroomerZones_CacheUpdateDate]
ON [dbo].[GroomerZones] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_GroomerZones_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[GroomerZones] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[CityId], changed.[Deleted], changed.[GroomerId], changed.[NeighborhoodId], changed.[StateId]
        EXCEPT
        SELECT previous.[Id], previous.[CityId], previous.[Deleted], previous.[GroomerId], previous.[NeighborhoodId], previous.[StateId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Pictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Pictures_CacheUpdateDate]
ON [dbo].[Pictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Pictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Pictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ContentType]), changed.[CreateDate], CONVERT(varbinary(max), changed.[DirectUrl]), CONVERT(varbinary(max), changed.[Extension]), CONVERT(varbinary(max), changed.[GuidName]), CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[OrginalName]), changed.[Size], CONVERT(varbinary(max), changed.[Url])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ContentType]), previous.[CreateDate], CONVERT(varbinary(max), previous.[DirectUrl]), CONVERT(varbinary(max), previous.[Extension]), CONVERT(varbinary(max), previous.[GuidName]), CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[OrginalName]), previous.[Size], CONVERT(varbinary(max), previous.[Url])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Files", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Files_CacheUpdateDate]
ON [dbo].[Files] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Files_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Files] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[ContentType]), changed.[CreateDate], CONVERT(varbinary(max), changed.[DirectUrl]), CONVERT(varbinary(max), changed.[Extension]), CONVERT(varbinary(max), changed.[Name]), CONVERT(varbinary(max), changed.[OrginalName]), changed.[Protected], changed.[Size], CONVERT(varbinary(max), changed.[Url])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[ContentType]), previous.[CreateDate], CONVERT(varbinary(max), previous.[DirectUrl]), CONVERT(varbinary(max), previous.[Extension]), CONVERT(varbinary(max), previous.[Name]), CONVERT(varbinary(max), previous.[OrginalName]), previous.[Protected], previous.[Size], CONVERT(varbinary(max), previous.[Url])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ContactUsGroups", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ContactUsGroups_CacheUpdateDate]
ON [dbo].[ContactUsGroups] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ContactUsGroups_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ContactUsGroups] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Active], CONVERT(varbinary(max), changed.[Label]), CONVERT(varbinary(max), changed.[Name]), changed.[Priority], CONVERT(varbinary(max), changed.[Roles])
        EXCEPT
        SELECT previous.[Id], previous.[Active], CONVERT(varbinary(max), previous.[Label]), CONVERT(varbinary(max), previous.[Name]), previous.[Priority], CONVERT(varbinary(max), previous.[Roles])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Countries", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Countries_CacheUpdateDate]
ON [dbo].[Countries] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Countries_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Countries] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[EnName]), CONVERT(varbinary(max), changed.[Name])
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[EnName]), CONVERT(varbinary(max), previous.[Name])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "States", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_States_CacheUpdateDate]
ON [dbo].[States] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_States_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[States] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Boundary].STSrid, changed.[Boundary].STAsBinary(), changed.[CountryId], CONVERT(varbinary(max), changed.[EnName]), CONVERT(varbinary(max), changed.[Name])
        EXCEPT
        SELECT previous.[Id], previous.[Boundary].STSrid, previous.[Boundary].STAsBinary(), previous.[CountryId], CONVERT(varbinary(max), previous.[EnName]), CONVERT(varbinary(max), previous.[Name])
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Cities", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Cities_CacheUpdateDate]
ON [dbo].[Cities] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Cities_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Cities] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Boundary].STSrid, changed.[Boundary].STAsBinary(), CONVERT(varbinary(max), changed.[Name]), changed.[StateId]
        EXCEPT
        SELECT previous.[Id], previous.[Boundary].STSrid, previous.[Boundary].STAsBinary(), CONVERT(varbinary(max), previous.[Name]), previous.[StateId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Neighborhoods", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Neighborhoods_CacheUpdateDate]
ON [dbo].[Neighborhoods] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Neighborhoods_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Neighborhoods] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Boundary].STSrid, changed.[Boundary].STAsBinary(), changed.[CityId], CONVERT(varbinary(max), changed.[Name]), changed.[RegionNumber]
        EXCEPT
        SELECT previous.[Id], previous.[Boundary].STSrid, previous.[Boundary].STAsBinary(), previous.[CityId], CONVERT(varbinary(max), previous.[Name]), previous.[RegionNumber]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "Parks", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_Parks_CacheUpdateDate]
ON [dbo].[Parks] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Parks_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[Parks] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], CONVERT(varbinary(max), changed.[AddressValue]), changed.[Location].STSrid, changed.[Location].STAsBinary(), CONVERT(varbinary(max), changed.[Name]), changed.[NeighborhoodId], changed.[PictureId], changed.[Suggested]
        EXCEPT
        SELECT previous.[Id], CONVERT(varbinary(max), previous.[AddressValue]), previous.[Location].STSrid, previous.[Location].STAsBinary(), CONVERT(varbinary(max), previous.[Name]), previous.[NeighborhoodId], previous.[PictureId], previous.[Suggested]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ParkPictures", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ParkPictures_CacheUpdateDate]
ON [dbo].[ParkPictures] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ParkPictures_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ParkPictures] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], CONVERT(varbinary(max), changed.[Label]), changed.[ParkId], changed.[PictureId]
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], CONVERT(varbinary(max), previous.[Label]), previous.[ParkId], previous.[PictureId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ReminderCycles", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ReminderCycles_CacheUpdateDate]
ON [dbo].[ReminderCycles] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ReminderCycles_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ReminderCycles] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Cycle], changed.[Deleted], CONVERT(varbinary(max), changed.[Name]), changed.[UnitId]
        EXCEPT
        SELECT previous.[Id], previous.[Cycle], previous.[Deleted], CONVERT(varbinary(max), previous.[Name]), previous.[UnitId]
    );
END");
            migrationBuilder.AddColumn<DateTime>(name: "UpdateDate", table: "ReminderTypes", type: "datetime2", nullable: false, defaultValueSql: "SYSDATETIME()");
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[TR_ReminderTypes_CacheUpdateDate]
ON [dbo].[ReminderTypes] AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ReminderTypes_CacheUpdateDate]')) > 1 RETURN;
    DECLARE @now datetime2(7) = SYSDATETIME();
    UPDATE target SET [UpdateDate] = CASE
        WHEN previous.[UpdateDate] >= @now THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate])
        ELSE @now END
    FROM [dbo].[ReminderTypes] target
    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
    WHERE previous.[Id] IS NULL
       OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
       OR EXISTS (
        SELECT changed.[Id], changed.[Deleted], CONVERT(varbinary(max), changed.[Name])
        EXCEPT
        SELECT previous.[Id], previous.[Deleted], CONVERT(varbinary(max), previous.[Name])
    );
END");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Banners_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_BaseDetails_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Details_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_StaticPages_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Galleries_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_GalleryItems_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_StoryGroups_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_StoryItems_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Categories_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Brands_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Posts_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_PostFiles_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_PostPictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Features_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_FeatureItems_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Pets_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_PetBreeds_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_PetBreedCharacteristics_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Codes_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_CodeGroups_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_WeekDays_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Products_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ProductItems_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ProductPictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ProductFiles_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ProductFeatureValues_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Varieties_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_VarietyItems_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Stores_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Assistances_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_AssistanceGroups_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_AssistanceQuestionnaires_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Expertises_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Clinics_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ClinicTypes_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ClinicServices_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ClinicServicePackages_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ClinicServicePackagePictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ClinicPictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Coaches_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_CoachServices_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_CoachServicePackages_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_CoachServicePackagePictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_CoachPictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Groomers_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_GroomerServices_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_GroomerServicePackages_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_GroomerServicePackagePictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_GroomerPictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Pansions_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_PansionPictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Schools_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_SchoolCourses_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_SchoolCourseSessions_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_SchoolCourseVideos_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_SchoolPictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ConsultationPackages_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_SubscriptionPlans_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ClinicServicePackageTypes_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_CoachServicePackageTypes_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Providers_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ProviderRoles_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ClinicTimes_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_CoachTimes_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_GroomerTimes_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ClinicZones_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_CoachZones_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_GroomerZones_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Pictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Files_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ContactUsGroups_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Countries_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_States_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Cities_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Neighborhoods_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Parks_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ParkPictures_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ReminderCycles_CacheUpdateDate];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ReminderTypes_CacheUpdateDate];");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Banners");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "BaseDetails");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Details");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "StaticPages");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Galleries");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "GalleryItems");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "StoryGroups");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "StoryItems");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "Categories", type: "datetime2", nullable: false, oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: false, oldDefaultValueSql: "SYSDATETIME()");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "Brands", type: "datetime2", nullable: false, oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: false, oldDefaultValueSql: "SYSDATETIME()");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "Posts", type: "datetime2", nullable: false, oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: false, oldDefaultValueSql: "SYSDATETIME()");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "PostFiles");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "PostPictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Features");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "FeatureItems");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Pets");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "PetBreeds");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "PetBreedCharacteristics");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Codes");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "CodeGroups");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "WeekDays");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "Products", type: "datetime2", nullable: false, oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: false, oldDefaultValueSql: "SYSDATETIME()");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ProductItems");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ProductPictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ProductFiles");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ProductFeatureValues");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Varieties");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "VarietyItems");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Stores");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Assistances");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "AssistanceGroups");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "AssistanceQuestionnaires");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Expertises");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Clinics");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ClinicTypes");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ClinicServices");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ClinicServicePackages");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ClinicServicePackagePictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ClinicPictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Coaches");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "CoachServices");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "CoachServicePackages");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "CoachServicePackagePictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "CoachPictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Groomers");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "GroomerServices");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "GroomerServicePackages");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "GroomerServicePackagePictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "GroomerPictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Pansions");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "PansionPictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Schools");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "SchoolCourses");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "SchoolCourseSessions");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "SchoolCourseVideos");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "SchoolPictures");
            migrationBuilder.AlterColumn<DateTime>(name: "UpdateDate", table: "ConsultationPackages", type: "datetime2", nullable: true, oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: true, oldDefaultValueSql: "SYSDATETIME()");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "SubscriptionPlans");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ClinicServicePackageTypes");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "CoachServicePackageTypes");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Providers");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ProviderRoles");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ClinicTimes");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "CoachTimes");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "GroomerTimes");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ClinicZones");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "CoachZones");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "GroomerZones");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Pictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Files");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ContactUsGroups");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Countries");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "States");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Cities");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Neighborhoods");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "Parks");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ParkPictures");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ReminderCycles");
            migrationBuilder.DropColumn(name: "UpdateDate", table: "ReminderTypes");
        }
    }
}
