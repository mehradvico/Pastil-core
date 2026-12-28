using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushNotificationSrv
{
    public class FcmSender : IFcmSender
    {
        public const string CustomerApp = "PastilCustomerAndroid";
        public const string AndroidChannelId = "pastil_default";

        private static readonly object InitLock = new();
        private static FirebaseApp _app;
        private static bool _initAttempted;

        private readonly FcmOptions _options;
        private readonly ILogger<FcmSender> _logger;

        public FcmSender(IOptions<FcmOptions> options, ILogger<FcmSender> logger)
        {
            _options = options.Value;
            _logger = logger;
        }

        public bool IsConfigured => ResolveApp() != null;

        private FirebaseApp ResolveApp()
        {
            if (_app != null || _initAttempted)
                return _app;

            lock (InitLock)
            {
                if (_app != null || _initAttempted)
                    return _app;

                _initAttempted = true;

                if (string.IsNullOrWhiteSpace(_options.ServiceAccountJson))
                {
                    _logger.LogWarning("FCM is not configured (Fcm:ServiceAccountJson / PASTIL_FCM_SERVICE_ACCOUNT_JSON is empty); push to Flutter apps will be skipped.");
                    return null;
                }

                try
                {
                    var credential = GoogleCredential.FromJson(_options.ServiceAccountJson);
                    _app = FirebaseApp.Create(new AppOptions { Credential = credential }, "pastil-fcm");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to initialize FirebaseApp from Fcm:ServiceAccountJson; push to Flutter apps will be skipped.");
                    _app = null;
                }

                return _app;
            }
        }

        public async Task<PushSendResult> SendAsync(
            string fcmToken,
            string title,
            string body,
            string url,
            string icon,
            string tag,
            string notificationId = null,
            string type = null,
            long? customerUserId = null, string customerPayload = null)
        {
            var app = ResolveApp();
            if (app == null || string.IsNullOrWhiteSpace(fcmToken))
                return PushSendResult.TransientFailure;

            var data = new Dictionary<string, string>
            {
                ["title"] = title ?? string.Empty,
                ["body"] = body ?? string.Empty,
                ["url"] = url ?? string.Empty,
                ["icon"] = icon ?? string.Empty,
                ["tag"] = tag ?? string.Empty,
                ["notificationId"] = notificationId ?? string.Empty,
                ["type"] = type ?? string.Empty
            };

            if (customerUserId.HasValue)
            {
                data["recipient"] = customerUserId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (customerPayload != null) data["interaction"] = customerPayload;
            }

            var hasImageUrl = Uri.TryCreate(icon, UriKind.Absolute, out var iconUri) &&
                (iconUri.Scheme == Uri.UriSchemeHttp || iconUri.Scheme == Uri.UriSchemeHttps);

            var apns = new ApnsConfig
            {
                Aps = new Aps
                {
                    ContentAvailable = true,
                    Sound = "notif.caf",
                    MutableContent = true
                }
            };

            if (!string.IsNullOrWhiteSpace(tag))
            {
                apns.Headers = new Dictionary<string, string>
                {
                    ["apns-collapse-id"] = tag.Length > 64 ? tag.Substring(0, 64) : tag
                };
            }

            var message = new Message
            {
                Token = fcmToken,
                Notification = customerUserId.HasValue ? null : new Notification
                {
                    Title = title,
                    Body = body,
                    ImageUrl = hasImageUrl ? icon : null
                },
                Data = data,
                Android = new AndroidConfig
                {
                    Priority = Priority.High,
                    Notification = customerUserId.HasValue ? null : new AndroidNotification
                    {
                        ChannelId = AndroidChannelId,
                        Sound = "default",
                        Tag = string.IsNullOrWhiteSpace(tag) ? null : tag,
                        ImageUrl = hasImageUrl ? icon : null
                    }
                },
                Apns = apns
            };

            try
            {
                await FirebaseMessaging.GetMessaging(app).SendAsync(message);
                return PushSendResult.Success;
            }
            catch (FirebaseMessagingException exception) when (
                exception.MessagingErrorCode == MessagingErrorCode.Unregistered ||
                exception.MessagingErrorCode == MessagingErrorCode.InvalidArgument)
            {
                _logger.LogInformation(exception, "Removing invalid/unregistered FCM token.");
                return PushSendResult.Expired;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "FCM delivery failed.");
                return PushSendResult.TransientFailure;
            }
        }
    }
}
