using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261209120000_AddPetResanVenueHandoff")]
    public class AddPetResanVenueHandoff : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>("DriverNote", "Trips", type: "nvarchar(1200)", maxLength: 1200, nullable: true);
            migrationBuilder.AddColumn<string>("UserFeedbackTagsJson", "Trips", type: "nvarchar(512)", maxLength: 512, nullable: true);
            migrationBuilder.AddColumn<DateTimeOffset>("VenueWaitingStartedAt", "Trips", type: "datetimeoffset", nullable: true);
            migrationBuilder.AddColumn<DateTimeOffset>("VenueWaitingEndedAt", "Trips", type: "datetimeoffset", nullable: true);
            migrationBuilder.AddColumn<double>("VenueWaitingUnitPrice", "Trips", type: "float", nullable: true);
            migrationBuilder.AddColumn<double>("VenueWaitingPrice", "Trips", type: "float", nullable: true);

            migrationBuilder.Sql(
                """
                DECLARE @Types TABLE (Label nvarchar(150), Title nvarchar(200), [Name] nvarchar(1000));

                INSERT INTO @Types (Label, Title, [Name])
                VALUES
                    (N'Trip.DriverAccepted', N'پذیرش سفر پت‌رسان', N'{driverName} سفر #{reserveCode} را پذیرفت و به سمت مبدأ می‌رود.'),
                    (N'Trip.ArrivedOrigin', N'رسیدن پت‌رسان به مبدأ', N'{driverName} به مبدأ مسیر {leg} سفر #{reserveCode} رسید.'),
                    (N'Trip.VenueDropOff', N'تحویل پت به مرکز', N'{driverName} پت سفر #{reserveCode} را به {venue} تحویل داد. زمان انتظار شروع شد.'),
                    (N'Trip.VenuePickedUp', N'تحویل گرفتن پت از مرکز', N'{driverName} پت سفر #{reserveCode} را از {venue} تحویل گرفت. هزینهٔ انتظار {waitingPrice} تومان است.'),
                    (N'Trip.PetDeliveredToCustomer', N'تحویل پت به مشتری', N'{driverName} پت سفر #{reserveCode} را به مشتری تحویل داد. سفر تکمیل شد.');

                UPDATE target SET IsActive = 1
                FROM NoticeTypes AS target
                INNER JOIN @Types AS source ON source.Label = target.Label;

                INSERT INTO NoticeTypes (Label, Title, [Name], NavigationTemplate, Importance, IsActive)
                SELECT source.Label, source.Title, source.[Name], N'/admin/trip', 2, 1
                FROM @Types AS source
                WHERE NOT EXISTS (SELECT 1 FROM NoticeTypes AS target WHERE target.Label = source.Label);
                """);

            migrationBuilder.Sql(
                """
                DECLARE @label nvarchar(100) = N'PushTripReviewRequested';
                IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
                    INSERT dbo.PushTypes (Name, Label) VALUES (N'درخواست نظر سفر پت‌رسان', @label);

                DECLARE @typeId bigint = (SELECT Id FROM dbo.PushTypes WHERE Label = @label);
                IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId = @typeId)
                    INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                    VALUES (@typeId, N'تجربهٔ پت‌رسان چطور بود؟',
                        N'سفر تکمیل شد. به پت‌رسان امتیاز بدهید و تجربهٔ سفرتان را با ما در میان بگذارید.',
                        N'/trip/{0}?review=1', N'trip-review-{0}', 1);

                UPDATE dbo.PushPatterns SET IsActive = 1 WHERE PushTypeId = @typeId;
                INSERT dbo.PushSettings (PushPatternId, IsEnabled)
                SELECT p.Id, 1 FROM dbo.PushPatterns p
                WHERE p.PushTypeId = @typeId AND NOT EXISTS (
                    SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id
                );
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE NoticeTypes
                SET IsActive = 0
                WHERE Label IN (
                    N'Trip.DriverAccepted', N'Trip.ArrivedOrigin', N'Trip.VenueDropOff',
                    N'Trip.VenuePickedUp', N'Trip.PetDeliveredToCustomer'
                );
                UPDATE dbo.PushPatterns SET IsActive = 0
                WHERE PushTypeId IN (SELECT Id FROM dbo.PushTypes WHERE Label = N'PushTripReviewRequested');
                """);

            migrationBuilder.DropColumn("VenueWaitingStartedAt", "Trips");
            migrationBuilder.DropColumn("VenueWaitingEndedAt", "Trips");
            migrationBuilder.DropColumn("VenueWaitingUnitPrice", "Trips");
            migrationBuilder.DropColumn("VenueWaitingPrice", "Trips");
            migrationBuilder.DropColumn("DriverNote", "Trips");
            migrationBuilder.DropColumn("UserFeedbackTagsJson", "Trips");
        }
    }
}
