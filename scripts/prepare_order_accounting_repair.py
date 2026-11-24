"""Prepare a financial repair from captured order evidence; never connects to a database."""
import json
import sys
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path

D = Decimal
ZERO = D(0)
TOLERANCE = D('0.01')


def amount(value):
    return ZERO if value is None else D(str(value))


def rounded(value, places='0.01'):
    return value.quantize(D(places), rounding=ROUND_HALF_UP)


def prepare(data):
    rows, protected, review, untouched = [], [], [], []
    for order in data['orders']:
        order_id = order['Id']
        if order['Permitted'] or order['HasSettlement']:
            protected.append({'id': order_id, 'code': order['OrderCode'], 'reason': 'Previously settled: financial amounts and settlement state are immutable.'})
            continue
        if not order['IsPaid'] or order['Deleted'] or order['ProductOrderStateId'] == 21:
            untouched.append(order_id)
            continue
        stores = [s for s in data['stores'] if s['ProductOrderId'] == order_id and not s['Deleted']]
        items = [i for i in data['items'] if any(s['Id'] == i['ProductOrderStoreId'] for s in stores) and not i['Deleted'] and i['Count'] > 0]
        try:
            if len(stores) != 1 or stores[0]['ProviderId'] is None:
                raise ValueError('No unambiguous single-store/provider allocation.')
            if not items or any(i['Edited'] for i in items) or stores[0]['Edited']:
                raise ValueError('Missing or edited historical item snapshots require manual review.')
            store = stores[0]
            gross = sum((amount(i['BasePrice']) * i['Count'] for i in items), ZERO)
            goods = sum((amount(i['Price']) * i['Count'] for i in items), ZERO)
            platform_product = sum((amount(i['PastilDiscountUnit']) * i['Count'] for i in items), ZERO)
            delivery = amount(store['DeliveryPrice'])
            if gross <= 0 or goods < 0 or platform_product < 0 or gross - goods - platform_product < 0:
                raise ValueError('Invalid captured product prices/discounts.')
            if abs(gross - amount(store['BasePrice'])) > TOLERANCE or abs(goods - amount(store['Price'])) > TOLERANCE:
                raise ValueError('Item and order-store price snapshots disagree.')
            if abs(goods + delivery - amount(store['PaymentPrice'])) > TOLERANCE:
                raise ValueError('Captured store payment does not equal goods plus courier.')
            coupon = amount(order['RebatePrice'])
            free_delivery = amount(order['ClubDeliveryDiscount'])
            if coupon > 0 and order['RebateSiteFundedPercent'] is None:
                raise ValueError('Historical coupon funding is not captured; current coupon settings are not evidence.')
            if free_delivery < 0 or free_delivery > delivery:
                raise ValueError('Invalid captured free-delivery funding.')
            if abs(amount(order['StoreShare']) + amount(order['SiteShare']) - amount(order['PaymentPrice'])) > TOLERANCE:
                raise ValueError('Historical aggregate shares do not conserve receipt; cannot infer the original rate.')
            rate = store['CommissionPercent']
            evidence = 'CapturedOrderStoreCommission'
            snapshots = [s for s in data['snapshots'] if s['SourceKey'] == order_id and s['CommissionSnapshotJson']]
            if rate is None and snapshots:
                rates = json.loads(snapshots[0]['CommissionSnapshotJson'])
                captured = {amount(rates[str(i['Id'])]) / 100 for i in items if str(i['Id']) in rates}
                if any(str(i['Id']) not in rates for i in items) or len(captured) != 1:
                    raise ValueError('Historical item commission evidence is incomplete or inconsistent.')
                rate = captured.pop()
                evidence = 'PaymentItemCommissionSnapshot'
            if rate is None:
                # Before funding columns existed, the two historical contracts used either goods
                # or goods+courier as the commission basis, restoring the captured platform subsidy.
                # Accept only a unique two-decimal rate reproducing the stored provider amount.
                if coupon or free_delivery:
                    raise ValueError('No captured commission rate for a subsidised coupon/delivery order.')
                candidates = {}
                for label, basis in [('LegacyGoodsOnly', goods + platform_product), ('LegacyGoodsAndCourier', goods + delivery + platform_product)]:
                    if basis <= 0:
                        continue
                    candidate = rounded((1 - amount(order['StoreShare']) / basis) * 100)
                    if 0 <= candidate <= 100 and abs(basis * (1 - candidate / 100) - amount(order['StoreShare'])) <= TOLERANCE:
                        candidates.setdefault(candidate, []).append(label)
                if len(candidates) != 1:
                    raise ValueError('Original commission rate cannot be uniquely recovered from captured monetary shares.')
                rate, contracts = next(iter(candidates.items()))
                evidence = '+'.join(contracts) + ':UniqueRateFromStoredShares'
            rate = amount(rate)
            if rate < 0 or rate > 100:
                raise ValueError('Historical commission rate is outside 0..100.')
            site_percent = amount(order['RebateSiteFundedPercent']) if coupon else D(100)
            site_coupon = rounded(coupon * site_percent / 100, '1')
            provider_coupon = coupon - site_coupon
            provider_product = gross - goods - platform_product
            commission = rounded(gross * rate / 100)
            provider = gross - commission - provider_product - provider_coupon
            pure_site = commission - platform_product - site_coupon - free_delivery
            raw_site = pure_site + delivery
            if abs(provider + raw_site - amount(order['PaymentPrice'])) > TOLERANCE:
                raise ValueError('Proposed shares do not conserve the recorded payment.')
            before = {key: order[key] for key in ['StoreShare', 'SiteShare', 'PastilFundedAmount', 'SiteFundedDiscount', 'ProviderFundedDiscount', 'RebateSiteFundedPercent']}
            after = {'StoreShare': provider, 'SiteShare': raw_site, 'PastilFundedAmount': platform_product,
                     'SiteFundedDiscount': platform_product + site_coupon + free_delivery,
                     'ProviderFundedDiscount': provider_product + provider_coupon, 'RebateSiteFundedPercent': site_percent}
            rows.append({'id': order_id, 'code': order['OrderCode'], 'storeId': store['Id'], 'rate': rate,
                         'evidence': evidence, 'before': before, 'after': after,
                         'pureSiteShare': pure_site, 'courierPrice': delivery, 'paymentPrice': order['PaymentPrice'],
                         'moneyChanged': abs(provider - amount(order['StoreShare'])) > TOLERANCE or abs(raw_site - amount(order['SiteShare'])) > TOLERANCE,
                         'order': order, 'store': store, 'items': items,
                         'completed': order['ProductOrderStatusId'] == 18 and order['UserReceived'] is not False})
        except (ValueError, KeyError, ArithmeticError) as error:
            review.append({'id': order_id, 'code': order['OrderCode'], 'reason': str(error)})
    return {'repairs': rows, 'protected': protected, 'manualReview': review, 'untouchedOrderIds': untouched,
            'originalSettlementLinks': data['settlements'],
            'summary': {'repairableOrders': len(rows), 'monetaryCorrections': sum(r['moneyChanged'] for r in rows),
                        'protectedSettledOrders': len(protected), 'manualReviewOrders': len(review),
                        'completedRepairableOrders': sum(r['completed'] for r in rows)}}


if __name__ == '__main__':
    audit_path = Path(sys.argv[1]).resolve()
    data = json.loads(audit_path.read_text(encoding='utf-8-sig'), parse_float=D)
    plan = prepare(data)
    plan['auditPath'] = str(audit_path)
    output = audit_path.with_name('repair-plan.json')
    output.write_text(json.dumps(plan, ensure_ascii=False, indent=2, default=str), encoding='utf-8')
    print(json.dumps({'summary': plan['summary'], 'manualReview': plan['manualReview'], 'planPath': str(output)}, ensure_ascii=False))
