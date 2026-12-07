using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261207223000_ScheduledCourierConfirmationReminder")]
    public class ScheduledCourierConfirmationReminder : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE ShippingSlots SET StartTime = CAST('10:00:00' AS time)
                WHERE Deleted = 0 AND StartTime = CAST('09:00:00' AS time) AND EndTime = CAST('13:00:00' AS time);

                UPDATE PushPatterns
                SET Title = N'سفارش زمان‌دار را تأیید کنید',
                    Body = N'لطفاً تا ساعت {1} سفارش زمان‌دار {0} را در اپ نماینده تأیید کنید تا پاستیل پیک را خودکار درخواست کند.'
                WHERE PushTypeId = 179 AND Tag = N'shipment-ready-now';

                DECLARE @Label nvarchar(100) = N'ProductOrderScheduledConfirmStore';
                DECLARE @Name nvarchar(200) = N'یادآوری تأیید سفارش زمان‌دار به فروشگاه';
                DECLARE @Body nvarchar(1000) = N'پاستیل' + CHAR(10) +
                    N'لطفاً تا %token2 سفارش زمان‌دار %token را در اپ نماینده تأیید کنید تا پاستیل پیک را خودکار درخواست کند.';

                IF NOT EXISTS (SELECT 1 FROM MessageTypes WHERE Label = @Label)
                    INSERT INTO MessageTypes (Name, Label, Body, Description, Pattern)
                    VALUES (@Name, @Label, @Body, @Name, @Body);

                DECLARE @SmsNumberId bigint = (
                    SELECT TOP (1) s.SmsNumberId FROM SmsSettings s
                    JOIN MessageTypes m ON m.Id = s.SmsTypeId
                    WHERE m.Label IN (N'ProductOrderReadyNowStore', N'ProductOrderSlotStore')
                    ORDER BY CASE WHEN m.Label = N'ProductOrderReadyNowStore' THEN 0 ELSE 1 END, s.Id);
                IF @SmsNumberId IS NULL SET @SmsNumberId = (SELECT TOP (1) Id FROM SmsNumbers ORDER BY Id);

                IF @SmsNumberId IS NOT NULL
                    INSERT INTO SmsSettings (SmsNumberId, SmsTypeId)
                    SELECT @SmsNumberId, m.Id FROM MessageTypes m WHERE m.Label = @Label
                    AND NOT EXISTS (SELECT 1 FROM SmsSettings s WHERE s.SmsTypeId = m.Id);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE s FROM SmsSettings s JOIN MessageTypes m ON m.Id = s.SmsTypeId
                WHERE m.Label = N'ProductOrderScheduledConfirmStore';

                UPDATE PushPatterns
                SET Title = N'موعد ارسال سفارش رسید',
                    Body = N'موعد ارسال سفارش {0} فرا رسیده است. آماده‌سازی کنید و تا ساعت {1} «آماده تحویل به پیک» را بزنید.'
                WHERE PushTypeId = 179 AND Tag = N'shipment-ready-now'
                    AND Title = N'سفارش زمان‌دار را تأیید کنید';
                """);
        }
    }
}
