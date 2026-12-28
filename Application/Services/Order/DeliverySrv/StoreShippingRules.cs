using Application.Common.Enumerable;
using Entities.Entities;
using Entities.Entities.ShippingField;
using System.Linq;

namespace Application.Services.Order.DeliverySrv
{
    /// <summary>
    /// روش‌های ارسالی که قیمت و پس‌کرایه‌بودنشان را خودِ فروشگاه تعیین می‌کند (تیپاکس، ماهکس، الوپیک)
    /// هر روش با محدوده‌ای که فروشگاه تعیین کرده نمایش داده می‌شود. الوپیک فقط مقصد تهران را پوشش می‌دهد.
    /// </summary>
    public static class StoreShippingRules
    {
        public const string PostLabel = nameof(DeliveryTypeEnum.DeliveryType_Post);
        public const string TipaxLabel = "DeliveryType_Tipax";
        public const string MahexLabel = "DeliveryType_Mahex";
        public const string AloPeykLabel = "DeliveryType_AloPeyk";
        internal static readonly string[] RetiredTypeLabels = { PostLabel, nameof(DeliveryTypeEnum.DeliveryType_InStore) };

        public static bool IsStorePriced(string label) =>
            label == TipaxLabel || label == MahexLabel || label == AloPeykLabel;

        internal static IQueryable<Delivery> WithoutRetiredTypes(this IQueryable<Delivery> deliveries) =>
            deliveries.Where(item => !RetiredTypeLabels.Contains(item.DeliveryType.Label));

        internal static IQueryable<Delivery> ActiveForStore(this IQueryable<Delivery> deliveries, long? storeId) =>
            deliveries.WithoutRetiredTypes().Where(item =>
                item.StoreId == storeId && item.DeliveryType.Active && item.Active && !item.Deleted);

        public static bool IsTehran(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            var n = name.Replace('ي', 'ی').Replace('ك', 'ک').Replace("\u200c", "").Replace(" ", "").Trim();
            return n == "تهران";
        }

        public static bool PastilCourierCovers(Store origin, Address destination)
        {
            if (origin?.Location == null || destination?.Location == null ||
                destination.CityId <= 0 || origin.CityId != destination.CityId || !IsTehran(destination.City?.Name))
                return false;

            var boundary = destination.City.Boundary;
            return boundary == null || (boundary.Intersects(origin.Location) && boundary.Intersects(destination.Location));
        }

        public static IQueryable<Delivery> AvailableForStore(this IQueryable<Delivery> deliveries, CartStore cartStore, Address address)
        {
            if (cartStore == null || address == null)
                return deliveries.Where(item => false);

            var active = deliveries.ActiveForStore(cartStore.StoreId);
            if (!PastilCourierCovers(cartStore.Store, address))
                active = active.Where(item => item.ShippingProvider != ShippingProviderEnum.Miare &&
                    item.DeliveryType.Label != nameof(DeliveryTypeEnum.DeliveryType_Miare));

            var cityId = address.CityId;
            var stateId = address.City?.StateId;
            var isTehran = IsTehran(address.City?.Name);
            return active.Where(item =>
                (item.CityId == cityId || (item.CityId == null && (item.StateId == null || item.StateId == stateId))) &&
                (isTehran || item.DeliveryType.Label != AloPeykLabel));
        }
    }
}
