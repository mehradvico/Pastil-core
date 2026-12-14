using Application.Common.Enumerable.Message;
using Application.Common.Enumerable.Sms;
using Application.Common.PostCommit;
using Application.Services.Setting.SmsSrv.Iface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Application.Common.Interface;
using RestSharp;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Setting.SmsSrv
{
    public class SmsService : ISmsService, IAdminRegistrationSmsDispatcher
    {
        internal const string IncompleteCheckoutSuppressed = "INCOMPLETE_CHECKOUT_SMS_SUPPRESSED";
        private const string OrderStaffUpdateSuppressed = "ORDER_STAFF_UPDATE_SMS_SUPPRESSED";

        private readonly IDataBaseContext _context;
        private readonly IPostCommitQueue _postCommit;
        public SmsService(IDataBaseContext _context, IPostCommitQueue postCommit = null)
        {
            this._context = _context;
            _postCommit = postCommit;
        }

        public async Task SendSmsGroupAsync(int pageSize = 100)
        {
            await SendGroupAsync(pageSize, false);
            await SendCampaignGroupAsync(pageSize);
        }

        public Task SendAdminRegistrationGroupAsync(int pageSize = 100) => SendGroupAsync(pageSize, true);

        private async Task SendGroupAsync(int pageSize, bool adminOnly)
        {
            var justNow = DateTime.Now;

            var labels = AdminRegistrationSms.Labels;
            var items = await _context.Smses
                .Where(s => labels.Contains(s.SmsType.Label) == adminOnly)
                .Where(s => s.SmsType.Label != SmsCampaignService.Label)
                .Where(s => s.IsSend == false && s.Status == null && (s.SendDate == null || (s.SendDate.HasValue && s.SendDate.Value < justNow)))
                .OrderBy(s => s.Id).Take(pageSize).AsTracking().ToListAsync();
            foreach (var group in items.GroupBy(s => s.SmsTypeId))
            {
                var smsSetting = await _context.SmsSettings.Include(s => s.SmsType)
                    .Include(s => s.SmsNumber).ThenInclude(s => s.SmsProvider)
                    .FirstOrDefaultAsync(s => s.SmsTypeId == group.Key);
                if (smsSetting != null)
                {
                    foreach (var sms in group)
                        await SendSmsAsync(smsSetting, sms);
                }
                else
                {
                    foreach (var sms in group)
                    {
                        sms.Status = false;
                        sms.StatusText = Resource.Notification.SettingsAreNotComplete;
                    }
                    await _context.SaveChangesAsync();
                }
            }
        }

        private async Task SendCampaignGroupAsync(int pageSize)
        {
            var now = DateTime.Now;
            var allowAutomatic = Application.Services.MarketingSrv.MarketingQuietHours.IsSmsAllowed(
                Application.Services.MarketingSrv.MarketingQuietHours.TehranNow());
            var messages = await _context.Smses.AsTracking()
                .Where(sms => sms.SmsType.Label == SmsCampaignService.Label && !sms.IsSend && sms.Status == null && sms.SendDate <= now)
                .Where(sms => allowAutomatic || sms.Token1 == null || !sms.Token1.StartsWith(SmsCampaignService.AutomaticBatchPrefix))
                .OrderBy(sms => sms.SendDate).ThenBy(sms => sms.Id).Take(pageSize).ToListAsync();

            foreach (var group in messages.GroupBy(sms => new { sms.Token3, sms.Sender }))
            {
                var sender = long.TryParse(group.Key.Token3, out var senderId)
                    ? await SmsCampaignService.DirectSenders(_context)
                        .SingleOrDefaultAsync(line => line.Id == senderId && line.Number == group.Key.Sender)
                    : null;

                foreach (var sms in group)
                {
                    var claimedAt = DateTime.Now;
                    var claimed = await _context.Smses.Where(row => row.Id == sms.Id && !row.IsSend && row.Status == null)
                        .ExecuteUpdateAsync(set => set.SetProperty(row => row.IsSend, true)
                            .SetProperty(row => row.SentDate, (DateTime?)claimedAt));
                    if (claimed != 1) continue;

                    sms.IsSend = true;
                    sms.SentDate = claimedAt;
                    if (sender != null)
                    {
                        await SendSingleKavenegarAsync(sender, sms, isCampaign: true);
                    }
                    else
                    {
                        sms.Status = false;
                        sms.StatusText = Resource.Notification.SettingsAreNotComplete;
                        await _context.SaveChangesAsync();
                    }
                }
            }
        }

        public async Task SendSmsAsync(MessageTypeEnum smsType, string receptor, string body = null, string token1 = null, string token2 = null, string token3 = null, string token4 = null, string token5 = null, DateTime? sendDate = null)
        {
            var label = smsType.ToString();
            if (IsIncompleteCheckoutReminder(label) || IsSuppressedOrderStaffUpdate(label)) return;

            var smsSetting = await _context.SmsSettings.Include(s => s.SmsType).Include(s => s.SmsNumber).ThenInclude(s => s.SmsProvider).FirstOrDefaultAsync(s => s.SmsType.Label == label);
            if (smsSetting != null)
            {
                var receptors = receptor.Split(',');
                foreach (var resp in receptors)
                {
                    var sms = new Sms() { SendDate = sendDate, CreateDate = DateTime.Now, Receptor = resp, SmsTypeId = smsSetting.SmsTypeId, Body = body, Token1 = token1, Token2 = token2, Token3 = token3, Token4 = token4, Token5 = token5 };
                    await _context.Smses.AddAsync(sms);
                    await _context.SaveChangesAsync();
                    if (sendDate != null) continue;
                    if (_postCommit?.IsActive == true && _context.CurrentTransaction != null)
                    {
                        var id = sms.Id;
                        _postCommit.Add($"payment-sms:{id}", services => services.GetRequiredService<SmsService>().DispatchQueuedAsync(id));
                    }
                    else await SendSmsAsync(smsSetting, sms);
                }
            }
        }
        private async Task DispatchQueuedAsync(long id)
        {
            var sms = await _context.Smses.AsTracking().FirstOrDefaultAsync(s => s.Id == id && !s.IsSend && s.Status == null);
            if (sms == null) return;
            var setting = await _context.SmsSettings.Include(s => s.SmsType).Include(s => s.SmsNumber).ThenInclude(n => n.SmsProvider)
                .FirstOrDefaultAsync(s => s.SmsTypeId == sms.SmsTypeId);
            if (setting != null) await SendSmsAsync(setting, sms);
        }

        private async Task SendSmsAsync(SmsSetting smsSetting, Sms sms)
        {
            var label = smsSetting.SmsType.Label;
            var suppressOrderStaffUpdate = IsSuppressedOrderStaffUpdate(label);
            if (suppressOrderStaffUpdate || IsIncompleteCheckoutReminder(label) || !await CanSendPansionRegistrationAsync(label, sms))
            {
                sms.IsSend = true;
                sms.Status = false;
                sms.StatusText = suppressOrderStaffUpdate ? OrderStaffUpdateSuppressed : IncompleteCheckoutSuppressed;
                await _context.SaveChangesAsync();
                return;
            }
            if (await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.DeferAsync(_context, smsId: sms.Id))
            {
                sms.SendDate = DateTime.Now.AddMinutes(15);
                await _context.SaveChangesAsync();
                return;
            }
            if (!await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.AllowAsync(_context, smsId: sms.Id))
            {
                sms.IsSend = true;
                sms.Status = false;
                sms.StatusText = "RESERVATION_AUTOMATION_NO_LONGER_CURRENT";
                await _context.SaveChangesAsync();
                return;
            }
            if (!await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.TryClaimAsync(_context, smsId: sms.Id)) return;
            sms.IsSend = true;
            _context.Smses.Update(sms);
            await _context.SaveChangesAsync();
            if (smsSetting.SmsNumber.SmsProvider.Label == SmsProviderEnum.Kavenegar.ToString())
            {
                await SendSingleKavenegarAsync(smsSetting.SmsNumber, sms);
            }
            else if (smsSetting.SmsNumber.SmsProvider.Label == SmsProviderEnum.KavenegarLookup.ToString())
            {
                await SendSingleKavenegarLookupAsync(smsSetting.SmsNumber, smsSetting.SmsType, sms);
            }
        }

        private static bool IsSuppressedOrderStaffUpdate(string label) => label is
            nameof(MessageTypeEnum.ProductOrderCancelRequest) or
            nameof(MessageTypeEnum.ProductOrderCancelledByAdminStore) or
            nameof(MessageTypeEnum.ProductOrderCancelledByStoreAdmin) or
            nameof(MessageTypeEnum.ProductOrderItemChangedByAdminStore) or
            nameof(MessageTypeEnum.ProductOrderReceivedAdmin) or
            nameof(MessageTypeEnum.ProductOrderReceivedStore) or
            nameof(MessageTypeEnum.ProductOrderNotReceivedAdmin) or
            nameof(MessageTypeEnum.ProductOrderSellerReminderStore) or
            nameof(MessageTypeEnum.ProductOrderReadyNowStore) or
            nameof(MessageTypeEnum.ProductOrderReadyUrgentStore) or
            nameof(MessageTypeEnum.ProductOrderScheduledConfirmStore);

        private static bool IsIncompleteCheckoutReminder(string label) => label is
            nameof(MessageTypeEnum.PaymentFailedReminder) or nameof(MessageTypeEnum.UnpaidReserveReminder) or
            nameof(MessageTypeEnum.ReserveFlowPaymentAdmin) or nameof(MessageTypeEnum.UserAbandonedCart);

        private static bool UsesPansionPaymentReference(string label) => label is
            nameof(MessageTypeEnum.PansionReserveForUser) or nameof(MessageTypeEnum.PansionReserveForPansion);

        private async Task<bool> CanSendPansionRegistrationAsync(string label, Sms sms)
        {
            if (UsesPansionPaymentReference(label))
                return long.TryParse(sms.Token5, out var id) && await _context.PansionReserves.AnyAsync(r => r.Id == id && r.IsReserved);

            if (label == nameof(MessageTypeEnum.AdminNewPansionReserve))
                return !string.IsNullOrWhiteSpace(sms.Token1) && await _context.PansionReserves.AnyAsync(r => r.ReserveCode == sms.Token1 && r.IsReserved);

            return true;
        }

        private async Task SendSingleKavenegarAsync(SmsNumber smsNumber, Sms sms, bool isCampaign = false)
        {
            try
            {
                using var client = new RestClient(smsNumber.SmsProvider.ServiceUrl + smsNumber.ApiKey + "/sms/send.json");
                var request = new RestRequest("", isCampaign ? Method.Post : Method.Get);
                if (isCampaign)
                {
                    request.AddParameter("receptor", sms.Receptor);
                    request.AddParameter("message", sms.Body);
                    request.AddParameter("sender", smsNumber.Number);
                    request.AddParameter("localid", sms.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                else
                {
                    request.AddQueryParameter("receptor", sms.Receptor);
                    request.AddQueryParameter("message", sms.Body);
                    request.AddQueryParameter("sender", smsNumber.Number);
                    request.AddQueryParameter("localid", sms.Id.ToString());
                }
                var response = await client.ExecuteAsync(request);
                var result = JObject.Parse(response.Content);
                var status = (int?)result["return"]?["status"];
                if (isCampaign)
                {
                    var entry = (result["entries"] as JArray)?.FirstOrDefault();
                    var messageId = (long?)entry?["messageid"];
                    sms.Status = status == 200 && messageId > 0;
                    sms.StatusText = sms.Status == true ? $"KAVENEGAR_ACCEPTED:{messageId}"
                        : status is > 0 and < 500 and not 200 ? $"KAVENEGAR_REJECTED:{status}" : SmsCampaignService.UnknownResult;
                    sms.Cost = (double?)entry?["cost"];
                }
                else
                {
                    sms.StatusText = response.Content;
                    sms.Status = status == 200;
                }
                sms.SentDate = DateTime.Now;
                sms.Sender = smsNumber.Number;
            }
            catch (Exception e)
            {
                sms.Status = false;
                sms.StatusText = isCampaign ? SmsCampaignService.UnknownResult : e.Message;
            }
            _context.Smses.Update(sms);
            await _context.SaveChangesAsync();
        }

        private async Task SendSingleKavenegarLookupAsync(SmsNumber smsNumber, MessageType messageType, Sms sms)
        {
            try
            {
                string restClient = smsNumber.SmsProvider.ServiceUrl + smsNumber.ApiKey + "/verify/lookup.json";
                var client = new RestClient(restClient);
                string template = messageType.Label.Replace("_", "");
                var request = new RestRequest("", Method.Get);
                request.AddQueryParameter("receptor", sms.Receptor);
                request.AddQueryParameter("template", template);
                AddLookupToken(request, "token", sms.Token1);
                AddLookupToken(request, "token2", sms.Token2);
                AddLookupToken(request, "token3", sms.Token3);
                AddLookupToken(request, "token10", sms.Token4);
                if (!UsesPansionPaymentReference(messageType.Label)) AddLookupToken(request, "token20", sms.Token5);
                var response = await client.ExecuteAsync(request);
                dynamic result = JsonConvert.DeserializeObject(response.Content);
                sms.StatusText = response.Content;
                int status = result.@return.status;
                if (status == 200)
                {
                    sms.Status = true;
                }
                else
                    sms.Status = false;

                sms.SentDate = DateTime.Now;
                _context.Smses.Update(sms);
                await _context.SaveChangesAsync();
            }
            catch (Exception e)
            {
                sms.Status = false;
                sms.StatusText = e.Message;
                _context.Smses.Update(sms);
                await _context.SaveChangesAsync();
            }
        }

        private static void AddLookupToken(RestRequest request, string name, string value)
        {
            var token = KavenegarLookupToken.Normalize(value);
            if (token != null)
                request.AddQueryParameter(name, token);
        }
    }
}
