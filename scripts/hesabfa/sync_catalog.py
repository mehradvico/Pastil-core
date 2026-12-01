"""Sellable catalog metadata import; bootstrap_common.py is prepended by the wrapper."""
from decimal import Decimal

ITEM_WRITABLE = ('Code','Name','ItemType','Unit','SubUnit','ConversionFactor','Barcode','BuyPrice','SellPrice',
    'PurchasesTitle','SalesTitle','Tag','Description','ProductCode','Active','SalesTaxable','PurchaseTaxable',
    'TaxType','TaxId','TaxUnit','ReorderPoint','LeadTime','MinimumOrder','NodeFamily','PriceList')


def limited(value, maximum):
    value = str(value or '').strip()
    if len(value.encode('utf-16-le')) // 2 <= maximum: return value
    return value.encode('utf-16-le')[:(maximum - 1) * 2].decode('utf-16-le', errors='ignore').rstrip() + '…'


def catalog_rows(api, prefix):
    result, skip = [], 0
    while True:
        page = api.read('item/getItems', {'queryInfo': {'take':100, 'skip':skip, 'sortBy':'Code', 'sortDesc':False,
            'filters':[{'property':'Tag','operator':'?*','value':prefix}]}})
        rows = page.get('List', [])
        if any(not str(row.get('Tag') or '').startswith(prefix) for row in rows):
            raise OperationError('Catalog tag filtering did not match the requested namespace.')
        result.extend(rows); skip += len(rows)
        if skip >= int(page.get('FilteredCount', 0)): return index_contacts(result)
        if not rows or skip > 100000: raise OperationError('Catalog pagination did not complete safely.')


def item_fields(row, prefix, multiplier, contact_code):
    provider_name = text(row.get('ProviderName'))
    if not provider_name:
        raise OperationError('Catalog provider name is missing; a visible group is never named with its ID.')
    price = Decimal(str(row['Price'])) * multiplier
    if not price.is_finite() or price <= 0 or price >= Decimal('1000000000000000'):
        raise OperationError('A catalog source price is invalid.')
    kinds = {'store':'فروشگاه','clinic':'کلینیک','groomer':'آرایشگاه','coach':'مربی','school':'مدرسه','pansion':'پانسیون','provider':'ارائه‌دهنده'}
    if row['VenueKind'] not in kinds: raise OperationError('An unknown catalog venue kind was supplied.')
    root = 'کالاها' if row['ItemType'] == 0 else 'خدمات'
    venue = limited(row['VenueName'], 60).replace(':', '؛')
    return {'tag': prefix + row['RowKey'], 'name':limited(row['Name'],100), 'itemType':row['ItemType'],
        'unit':row['Unit'], 'sellPrice':int(price) if price == price.to_integral_value() else float(price),
        'productCode':'PT-' + row['RowKey'], 'active':True,
        'nodeFamily':root + ':پاستیل:ارائه‌دهنده ' + limited(provider_name,60).replace(':','؛') + ':' + kinds[row['VenueKind']] + ' ' + str(row['VenueId']) + ' — ' + venue,
        'description':limited('ارائه‌دهنده: ' + provider_name + ' | شخص حسابفا: ' + contact_code + ' | ' + row['RowKey'] + ' | ' + row['Name'],250)}


def equivalent(field, a, b):
    if field == 'NodeFamily':
        left, right = [s.strip() for s in str(a).split(':')], [s.strip() for s in str(b).split(':')]
        # The documented plural goods root is returned as singular by the live API.
        if left[0] == 'کالاها': left[0] = 'کالا'
        if right[0] == 'کالاها': right[0] = 'کالا'
        return left == right
    if field in ('SellPrice','BuyPrice','Stock','ConversionFactor','ReorderPoint','LeadTime','MinimumOrder'):
        return Decimal(str(a or 0)) == Decimal(str(b or 0))
    return a == b or text(a) == text(b)


def verify_item(saved, desired, original=None):
    if not saved.get('Code'): raise OperationError('Saved catalog item has no accounting Code.')
    for key, value in desired.items():
        field = key[0].upper() + key[1:]
        if not equivalent(field, saved.get(field), value):
            raise OperationError('Catalog item verification failed for field: ' + field + '; tag=' + str(desired.get('tag','')))
    if original:
        for field in ITEM_WRITABLE + ('Stock',):
            if camel(field) not in desired and field in original and not equivalent(field, saved.get(field), original[field]):
                raise OperationError('An unrelated catalog field changed: ' + field)


def main():
    options = json.loads(base64.b64decode(sys.stdin.buffer.readline()))
    apply = options.get('apply') is True
    container = json.loads(command(['docker','inspect','pastil-api-container']))[0]
    settings, database, data_source, config_path = settings_for(container)
    account_id = hashlib.sha256(settings['ApiKey'].encode()).hexdigest().upper()[:16]
    if options.get('accountId') != account_id: raise OperationError('The remote account does not match the acquired production lock.')
    rows = read_snapshot(database, data_source, options)
    expected_keys = set()
    for row in rows:
        key = row.get('RowKey','')
        if not re.fullmatch(r'[A-Za-z]+:[1-9][0-9]*',key) or key in expected_keys or row.get('ItemType') not in (0,1) or row.get('ProviderId',0) <= 0:
            raise OperationError('Invalid or duplicate catalog source identity.')
        expected_keys.add(key)
    if len(rows) > 50000: raise OperationError('Catalog exceeds the explicit import limit.')
    prefix = 'Pastil/' + str(settings.get('Instance','Pastil')) + '/catalog:'
    api = Hesabfa(settings)
    years = api.read('setting/getFiscalYears')
    if not any(int(year['Id']) == int(settings['YearId']) and year.get('Closed') is False for year in years):
        raise OperationError('The configured fiscal year is missing or closed.')
    currency = api.read('setting/GetCurrency').get('Currency')
    if currency not in ('IRR','IRT'): raise OperationError('Unsupported target catalog currency.')
    multiplier = 10 if currency == 'IRR' else 1
    contacts = index_contacts(api.contacts('Pastil/' + str(settings.get('Instance','Pastil')) + '/provider:'))
    existing = catalog_rows(api,prefix)
    originals = {tag:dict(value) for tag,value in existing.items()}
    desired = {}
    for row in rows:
        provider_tag = 'Pastil/' + str(settings.get('Instance','Pastil')) + '/provider:' + str(row['ProviderId'])
        if provider_tag not in contacts: raise OperationError('A catalog provider has no verified Hesabfa contact mapping.')
        fields = item_fields(row,prefix,multiplier,contacts[provider_tag]['Code'])
        desired[fields['tag']] = fields
    obsolete = {tag for tag,value in existing.items() if tag not in desired and value.get('Active') is True}
    updates = {}
    for tag,fields in desired.items():
        if tag in existing:
            if int(existing[tag].get('ItemType',-1)) != fields['itemType']: raise OperationError('A mapped catalog item has a conflicting item type.')
            if any(not equivalent(key[0].upper()+key[1:],existing[tag].get(key[0].upper()+key[1:]),value) for key,value in fields.items()):
                updates[tag] = fields
    counts = {}
    for row in rows: counts[row['RowKey'].split(':')[0]] = counts.get(row['RowKey'].split(':')[0],0) + 1
    summary = {'mode':'apply' if apply else 'preview','selectedItems':len(rows),'products':sum(row['ItemType']==0 for row in rows),
        'services':sum(row['ItemType']==1 for row in rows),'providers':len({row['ProviderId'] for row in rows}),
        'bySource':counts,'missing':sum(tag not in existing for tag in desired),'toUpdate':len(updates),'toDeactivate':len(obsolete),
        'currency':currency,'financialAutoSync':False,'stockWrites':0,'financialDocumentsWritten':0}
    emit(summary)
    if updates:
        mismatch_counts = {}
        node_diagnostics = []
        for tag, fields in updates.items():
            for key, value in fields.items():
                field = key[0].upper() + key[1:]
                if not equivalent(field, existing[tag].get(field), value):
                    mismatch_counts[field] = mismatch_counts.get(field,0) + 1
                    if field == 'NodeFamily' and len(node_diagnostics) < 3:
                        actual = [s.strip() for s in str(existing[tag].get(field) or '').split(':')]
                        wanted = [s.strip() for s in str(value).split(':')]
                        node_diagnostics.append({'sourceKey':tag[len(prefix):], 'actualRoot':actual[0], 'expectedRoot':wanted[0],
                            'actualDepth':len(actual),'expectedDepth':len(wanted),
                            'differentSegments':[i for i in range(min(len(actual),len(wanted))) if actual[i]!=wanted[i]]})
        emit({'changedFieldCounts':mismatch_counts,'categoryDiagnostics':node_diagnostics})
    if not apply: return
    backup = private_report(config_path,'hesabfa-catalog-before',{'items':list(existing.values())})
    pending = []
    for tag,fields in desired.items():
        if tag not in existing: pending.append((tag,fields,None))
        elif tag in updates: pending.append((tag,fields,existing[tag]))
    for tag in sorted(obsolete): pending.append((tag,{'tag':tag,'active':False},existing[tag]))
    for offset in range(0,len(pending),40):
        batch = pending[offset:offset+40]
        payload = []
        for tag,fields,original in batch:
            item = {camel(key):original[key] for key in ITEM_WRITABLE if key in original} if original else {}
            item.update(fields); payload.append(item)
        request_key = 'catalog:' + account_id + ':' + json.dumps(payload,ensure_ascii=True,sort_keys=True,separators=(',',':'))
        request_id = uuid.UUID(bytes_le=hashlib.sha256(request_key.encode()).digest()[:16])
        write_error = None
        try:
            saved = api.call('item/batchSave',{'items':payload},request_id)
            saved_index = index_contacts(saved)
        except OperationError as error:
            write_error = error
            # Reconcile all stable tags after an uncertain/partial batch; never repeat anonymous creates.
            saved_index = catalog_rows(api,prefix)
        for tag,fields,original in batch:
            if tag not in saved_index:
                raise OperationError('A catalog batch is incomplete; reconcile the stable source tags before retrying.'
                    + (' ' + str(write_error) if write_error else ''))
            verify_item(saved_index[tag],fields,original)
            existing[tag] = saved_index[tag]
        emit({'processed':min(offset+40,len(pending)),'totalChanges':len(pending)})
    final = catalog_rows(api,prefix)
    for tag,fields in desired.items():
        if tag not in final: raise OperationError('A selected catalog tag is missing during final readback.')
        verify_item(final[tag],fields,originals.get(tag))
    for tag in obsolete: verify_item(final[tag],{'tag':tag,'active':False},originals[tag])
    summary.update(completed=True,verifiedItems=len(desired),created=sum(tag not in originals for tag in desired),
        updated=len(updates),deactivated=len(obsolete),backup=backup)
    summary['report'] = private_report(config_path,'hesabfa-catalog',summary)
    emit(summary)


try:
    main()
except Exception as error:
    emit({'error':type(error).__name__,'message':str(error) if isinstance(error,OperationError) else 'Catalog import failed; private values suppressed.'})
    raise SystemExit(1)
