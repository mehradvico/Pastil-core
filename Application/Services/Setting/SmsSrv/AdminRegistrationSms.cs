using Application.Common.Enumerable;
using Application.Common.Enumerable.Message;
using Application.Common.Security;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Setting.SmsSrv
{
    public static class AdminRegistrationSms
    {
        public static readonly string[] Labels = {
            nameof(MessageTypeEnum.AdminNewProductOrder), nameof(MessageTypeEnum.AdminNewClinicReserve),
            nameof(MessageTypeEnum.AdminNewPansionReserve), nameof(MessageTypeEnum.AdminNewCoachReserve),
            nameof(MessageTypeEnum.AdminNewSchoolReserve), nameof(MessageTypeEnum.AdminNewGroomerReserve),
            nameof(MessageTypeEnum.AdminNewPetResanTrip)
        };

        public static async Task QueueAsync(IDataBaseContext context, ILogger logger, MessageTypeEnum type,
            string code, string customerName, string venueName, string legacyCode = null)
        {
            try
            {
                if (!Labels.Contains(type.ToString()) || string.IsNullOrWhiteSpace(code))
                    throw new ArgumentException("Unsupported admin registration SMS or missing reference code.");
                var setting = await context.SmsSettings.AsNoTracking()
                    .Where(s => s.SmsType.Label == type.ToString()).Select(s => new { s.SmsTypeId }).FirstOrDefaultAsync();
                if (setting == null)
                {
                    logger.LogWarning("Admin registration SMS {Type} is not configured for reference {Code}.", type, code);
                    return;
                }
                var mobiles = await context.Users.AsNoTracking()
                    .Where(user => !user.Deleted && !user.Locked &&
                        (SuperAdminIdentity.AdminRoleIds.Contains(user.RoleId) || context.Roles.Any(role =>
                            role.Id == user.RoleId && role.Permissions.Any(permission =>
                                !permission.Deleted && permission.Area == "Admin"))))
                    .Select(user => user.Mobile)
                    .ToListAsync();
                var recipients = mobiles.Select(SuperAdminIdentity.NormalizeMobile)
                    .Where(mobile => mobile.Length == 11 && mobile.StartsWith("09"))
                    .Distinct()
                    .ToArray();
                if (recipients.Length == 0)
                {
                    logger.LogWarning("Admin registration SMS {Type} has no active admin recipient for reference {Code}.", type, code);
                    return;
                }
                var token = KavenegarLookupToken.Normalize(code);
                await using var transaction = context.CurrentTransaction == null
                    ? await context.BeginTransactionAsync(IsolationLevel.ReadCommitted) : null;
                await context.AcquireTransactionLockAsync($"admin-registration-sms:{type}:{legacyCode ?? token}");
                var queuedRecipients = await context.Smses.AsNoTracking()
                    .Where(s => s.SmsTypeId == setting.SmsTypeId && s.StatusText != SmsService.IncompleteCheckoutSuppressed &&
                        (s.Token1 == token || legacyCode != null && s.Token1 == legacyCode))
                    .Select(s => s.Receptor)
                    .ToListAsync();
                var now = DateTime.Now;
                foreach (var recipient in recipients.Except(queuedRecipients.Select(SuperAdminIdentity.NormalizeMobile)))
                {
                    context.Smses.Add(new Sms
                    {
                        SmsTypeId = setting.SmsTypeId, Receptor = recipient,
                        Token1 = token,
                        Token2 = KavenegarLookupToken.Normalize(customerName) ?? "نامشخص",
                        Token3 = KavenegarLookupToken.Normalize(venueName) ?? "پاستیل",
                        CreateDate = now, SendDate = now, IsSend = false
                    });
                }
                await context.SaveChangesAsync();
                if (transaction != null) await transaction.CommitAsync();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Queueing admin registration SMS {Type} for {Code} failed.", type, code);
            }
        }

        private sealed record ReservationInfo(string Code, string Customer, string Venue);

        public static async Task QueueReservationAsync(IDataBaseContext context, ILogger logger, MessageTypeEnum type, long id)
        {
            try
            {
                ReservationInfo info = type switch
                {
                    MessageTypeEnum.AdminNewClinicReserve => await context.ClinicReserves.Where(r => r.Id == id)
                        .Select(r => new ReservationInfo(r.ReserveCode, r.Booker.FirstName + " " + r.Booker.LastName, r.Clinic.Name)).FirstOrDefaultAsync(),
                    MessageTypeEnum.AdminNewCoachReserve => await context.CoachReserves.Where(r => r.Id == id)
                        .Select(r => new ReservationInfo(r.ReserveCode, r.Booker.FirstName + " " + r.Booker.LastName, r.Coach.Name)).FirstOrDefaultAsync(),
                    MessageTypeEnum.AdminNewGroomerReserve => await context.GroomerReserves.Where(r => r.Id == id)
                        .Select(r => new ReservationInfo(r.ReserveCode, r.Booker.FirstName + " " + r.Booker.LastName, r.Groomer.Name)).FirstOrDefaultAsync(),
                    MessageTypeEnum.AdminNewPansionReserve => await context.PansionReserves.Where(r => r.Id == id)
                        .Select(r => new ReservationInfo(r.ReserveCode, r.Booker.FirstName + " " + r.Booker.LastName, r.Pansion.Name)).FirstOrDefaultAsync(),
                    MessageTypeEnum.AdminNewSchoolReserve => await context.SchoolReserves.Where(r => r.Id == id)
                        .Select(r => new ReservationInfo(r.ReserveCode, r.Booker.FirstName + " " + r.Booker.LastName, r.SchoolCourse.School.Name)).FirstOrDefaultAsync(),
                    _ => null
                };
                if (info != null)
                    await QueueAsync(context, logger, type, info.Code, info.Customer, info.Venue);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Loading admin reservation SMS {Type} for {Id} failed.", type, id);
            }
        }

        public static async Task QueueTripAsync(IDataBaseContext context, ILogger logger, long id)
        {
            try
            {
                var info = await context.Trips.AsNoTracking().Where(t => t.Id == id && (!t.PaidWithReserve || t.IsPaid))
                    .Select(t => new {
                        t.ReserveCode, Name = t.User.FirstName + " " + t.User.LastName,
                        Venue = t.ClinicReserveId != null ? t.ClinicReserve.Clinic.Name :
                            t.CoachReserveId != null ? t.CoachReserve.Coach.Name :
                            t.GroomerReserveId != null ? t.GroomerReserve.Groomer.Name :
                            t.PansionReserveId != null ? t.PansionReserve.Pansion.Name :
                            t.SchoolReserveId != null ? t.SchoolReserve.SchoolCourse.School.Name :
                            "پت‌رسان پاستیل"
                    }).FirstOrDefaultAsync();
                if (info != null)
                    await QueueAsync(context, logger, MessageTypeEnum.AdminNewPetResanTrip, info.ReserveCode, info.Name, info.Venue, id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Loading admin trip SMS for {Id} failed.", id);
            }
        }
    }

    public interface IAdminRegistrationSmsDispatcher
    {
        Task SendAdminRegistrationGroupAsync(int pageSize = 100);
    }
}
