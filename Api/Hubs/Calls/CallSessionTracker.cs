using System;
using System.Collections.Concurrent;

namespace Api.Hubs
{
    /// <summary>
    /// نگه‌داری وضعیت درون‌حافظه‌ای شرکت‌کنندگان هر تماس درون‌برنامه‌ای (برای هر نمونه از سرویس API - در صورت
    /// افزایش تعداد نمونه‌ها در آینده باید به یک بک‌اند مشترک مثل Redis منتقل شود).
    /// </summary>
    public class CallSessionTracker : Application.Services.ReservationTransferSrv.IVenueCallActivity
    {
        public record WaitingCallInfo(long BookerId, string CallerName, bool IsVideo = false);

        private readonly ConcurrentDictionary<long, ConcurrentDictionary<string, long>> _participantsByReserve = new();

        private readonly ConcurrentDictionary<long, WaitingCallInfo> _waitingByReserve = new();

        private readonly ConcurrentDictionary<long, DateTime> _connectedSince = new();

        public bool MarkConnected(long callKey) => _connectedSince.TryAdd(callKey, DateTime.Now);

        public int TakeConnectedSeconds(long callKey) =>
            _connectedSince.TryRemove(callKey, out var since)
                ? Math.Max(0, (int)Math.Round((DateTime.Now - since).TotalSeconds))
                : 0;

        public int Join(long reserveId, string connectionId, long userId, long? bookerId = null, string callerName = null, bool isVideo = false)
        {
            var group = _participantsByReserve.GetOrAdd(reserveId, _ => new ConcurrentDictionary<string, long>());
            group[connectionId] = userId;
            var count = group.Count;

            if (count == 1 && bookerId.HasValue && userId != bookerId.Value)
            {
                _waitingByReserve[reserveId] = new WaitingCallInfo(bookerId.Value, callerName, isVideo);
            }
            else if (count > 1)
            {
                _waitingByReserve.TryRemove(reserveId, out _);
            }

            return count;
        }

        public bool TakeWaiting(long key, long recipient) =>
            _waitingByReserve.TryGetValue(key, out var item) && item.BookerId == recipient &&
            _waitingByReserve.TryRemove(new KeyValuePair<long, WaitingCallInfo>(key, item));

        // One device per participant. Consuming the invitation also serializes answer versus decline.
        public int JoinTrip(long key, string connectionId, long userId, long recipient, string callerName)
        {
            var group = _participantsByReserve.GetOrAdd(key, _ => new ConcurrentDictionary<string, long>());
            lock (group)
            {
                if (group.Values.Contains(userId)) return 0;
                if (userId == recipient && (!TakeWaiting(key, recipient) || group.Count != 1)) return 0;
                if (userId != recipient && !group.IsEmpty) return 0;
                return Join(key, connectionId, userId, recipient, callerName);
            }
        }

        public bool IsWaiting(long key, long userId) =>
            _waitingByReserve.TryGetValue(key, out var call) && call.BookerId == userId;

        public bool HasParticipants(string kind, long reserveId)
        {
            var key = kind == "clinic" ? Application.Services.ClinicSrvs.ClinicCallRules.KeyFor(reserveId)
                : Application.Services.CoachSrvs.CoachCallRules.KeyFor(reserveId);
            return _participantsByReserve.TryGetValue(key, out var group) && !group.IsEmpty;
        }

        public bool IsParticipant(long reserveId, string connectionId, long userId) =>
            _participantsByReserve.TryGetValue(reserveId, out var group) &&
            group.TryGetValue(connectionId, out var participantUserId) &&
            participantUserId == userId;

        public (long ReserveId, int Remaining)? Leave(string connectionId)
        {
            foreach (var pair in _participantsByReserve)
            {
                if (pair.Value.TryRemove(connectionId, out _))
                {
                    if (pair.Value.IsEmpty)
                    {
                        _waitingByReserve.TryRemove(pair.Key, out _);
                    }
                    return (pair.Key, pair.Value.Count);
                }
            }
            return null;
        }

        public void RemoveCall(long reserveId)
        {
            _participantsByReserve.TryRemove(reserveId, out _);
            _waitingByReserve.TryRemove(reserveId, out _);
        }

        public (long ReserveId, string CallerName, bool IsVideo)? FindPendingCallForBooker(long bookerUserId)
        {
            foreach (var pair in _waitingByReserve)
            {
                if (pair.Value.BookerId == bookerUserId)
                {
                    return (pair.Key, pair.Value.CallerName, pair.Value.IsVideo);
                }
            }
            return null;
        }
    }
}
