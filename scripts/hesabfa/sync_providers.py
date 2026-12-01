def enrich_contact(api, tag, code, source):
    current = api.read('contact/get', {'code': code})
    if current.get('Tag') != tag or current.get('Code') != code:
        raise OperationError('Contact identity changed before enrichment.')
    payload, changes = fill_missing(current, source)
    if not changes:
        return current, payload, changes
    try:
        saved = api.call('contact/save', {'contact': payload}, uuid.uuid4())
        verify(saved, current, payload, changes)
    except (OperationError, ValueError) as write_error:
        # Read the existing Code after an uncertain write; never create another contact.
        saved = api.read('contact/get', {'code': code})
        try:
            verify(saved, current, payload, changes)
        except ValueError as error:
            if isinstance(write_error, ApiError): raise write_error from None
            raise OperationError(str(error)) from None
    return current, payload, changes


def main():
    options = json.loads(base64.b64decode(sys.stdin.buffer.readline()))
    apply = options.get('apply') is True
    enrich = options.get('enrich') is True
    container = json.loads(command(['docker', 'inspect', 'pastil-api-container']))[0]
    settings, database, data_source, config_path = settings_for(container)
    if options.get('accountId') != hashlib.sha256(settings['ApiKey'].encode()).hexdigest().upper()[:16]:
        raise OperationError('The remote Hesabfa account does not match the acquired production lock.')
    business = hashlib.sha256(settings['ApiKey'].encode()).hexdigest()[:16]
    with open('/var/lock/pastil-hesabfa-providers-' + business + '.lock', 'a') as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise OperationError('Another provider bootstrap is already running.')
        api = Hesabfa(settings)
        years = api.read('setting/getFiscalYears')
        if not any(int(year['Id']) == int(settings['YearId']) for year in years):
            raise OperationError('The configured fiscal year does not exist in this Hesabfa account.')
        providers = read_providers(database, data_source, options)
        if enrich: decrypt_provider_fields(container, config_path, providers, options.get('includeSettlement') is True)
        instance = str(settings.get('Instance', 'Pastil'))
        if not instance or len(instance) > 40:
            raise OperationError('Invalid Hesabfa instance namespace.')
        prefix = 'Pastil/' + instance + '/provider:'
        existing = index_contacts(api.contacts(prefix))
        expected = {prefix + str(row['ProviderId']): row for row in providers}
        sources = {tag: profile(provider) for tag, provider in expected.items()} if enrich else {}
        plans = {tag: fill_missing(existing[tag], sources[tag])[1] for tag in expected if tag in existing} if enrich else {}
        preview = {
            'mode': 'apply' if apply else 'preview', 'selectedProviders': len(providers),
            'activeProviders': sum(bool(row['Active']) for row in providers),
            'approvedProviders': sum(bool(row['Approved']) for row in providers),
            'alreadyPresent': sum(tag in existing for tag in expected),
            'missing': sum(tag not in existing for tag in expected),
            'sampleProviderIds': [row['ProviderId'] for row in providers[:5]],
            'financialAutoSync': False,
        }
        if enrich:
            preview['enrich'] = True
            preview['contactsToEnrich'] = sum(bool(fields) for fields in plans.values())
            preview['sourceFieldCoverage'] = {field: sum(field in source for source in sources.values())
                for field in sorted({field for source in sources.values() for field in source if not field.startswith('_')})}
            preview['providersWithApprovedSettlement'] = sum(source.get('_BankRecords', 0) > 0 for source in sources.values())
            preview['approvedSettlementRecords'] = sum(source.get('_BankRecords', 0) for source in sources.values())
            preview['maxPlannedNoteLength'] = max((len(str(fill_missing(existing[tag], sources[tag])[0].get('note') or '')) for tag in plans), default=0)
            preview['fieldsToFill'] = {field: sum(field in fields for fields in plans.values())
                for field in sorted({field for fields in plans.values() for field in fields})}
        emit(preview)
        if not apply:
            return
        created = 0
        recovered = 0
        enriched = 0
        filled_counts = {}
        enrichment_checks = {}
        failed = []
        backup = private_report(config_path, 'hesabfa-provider-contacts-before-enrich',
            {'atUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
             'contacts': [existing[tag] for tag in expected if tag in existing]}) if enrich else None
        for count, (tag, provider) in enumerate(expected.items(), 1):
            if tag not in existing:
                contact = {'name': provider['Name'], 'contactType': 0, 'tag': tag,
                           'isVendor': True, 'isCustomer': False, 'active': True,
                           'nodeFamily': 'اشخاص:ارائه‌دهندگان پاستیل'}
                if enrich:
                    contact.update(create_profile_fields(sources[tag]))
                # Match .NET new Guid(SHA256(value)[0..16]) byte-for-byte. This also
                # protects a concurrent API import after both readers observed a missing tag.
                account_id = hashlib.sha256(settings['ApiKey'].encode()).hexdigest().upper()[:16]
                request_key = 'Pastil/' + account_id + '/contact:' + tag
                request_id = uuid.UUID(bytes_le=hashlib.sha256(request_key.encode()).digest()[:16])
                try:
                    saved = api.call('contact/save', {'contact': contact}, request_id)
                    if not isinstance(saved, dict) or saved.get('Tag') != tag or not saved.get('Code'):
                        raise OperationError('Saved contact identity was not verified.')
                    existing[tag] = saved
                    created += 1
                except OperationError as error:
                    # A lost response can be a successful write. Resolve the immutable tag before doing anything else.
                    found = index_contacts(api.contacts(tag, exact=True))
                    if tag in found:
                        existing[tag] = found[tag]
                        recovered += 1
                    else:
                        failed.append({'providerId': provider['ProviderId'], 'reason': str(error)})
                        emit({'deferredProviderId': provider['ProviderId'], 'reason': str(error)})
                        # No unbounded sequence of creates following an outage or authentication failure.
                        break
            if enrich:
                try:
                    original, filled, changes = enrich_contact(api, tag, existing[tag]['Code'], sources[tag])
                    if changes:
                        enriched += 1
                        enrichment_checks[tag] = (original, filled, changes)
                        for field in changes: filled_counts[field] = filled_counts.get(field, 0) + 1
                except OperationError as error:
                    failed.append({'providerId': provider['ProviderId'], 'reason': str(error)})
                    emit({'deferredProviderId': provider['ProviderId'], 'reason': str(error),
                          'sourceFieldLengths': {key: len(str(value)) for key, value in sources[tag].items() if not key.startswith('_')}})
                    break
            if count % 10 == 0 or count == len(expected):
                emit({'processed': count, 'total': len(expected), 'created': created, 'recovered': recovered, 'enriched': enriched})
        verified = index_contacts(api.contacts(prefix))
        missing = [row['ProviderId'] for tag, row in expected.items() if tag not in verified]
        for tag, (original, filled, changes) in enrichment_checks.items():
            try:
                verify(verified[tag], original, filled, changes)
            except (ValueError, KeyError) as error:
                failed.append({'providerId': expected[tag]['ProviderId'], 'reason': str(error)})
        summary = {
            'completed': not failed and not missing,
            'selectedProviders': len(providers), 'created': created, 'recovered': recovered,
            'alreadyPresent': preview['alreadyPresent'],
            'verifiedProviders': sum(tag in verified for tag in expected),
            'verifiedVendors': sum(tag in verified and verified[tag].get('IsVendor') is True for tag in expected),
            'groupedProviders': sum(tag in verified and verified[tag].get('NodeName') == 'ارائه‌دهندگان پاستیل' for tag in expected),
            'missingProviderIds': missing, 'failures': failed,
            'contactFamily': 'اشخاص:ارائه‌دهندگان پاستیل', 'financialDocumentsWritten': 0,
            'financialAutoSync': False,
            'sampleContacts': [{'providerId': provider['ProviderId'], 'code': verified[tag]['Code']}
                               for tag, provider in list(expected.items())[:5] if tag in verified],
            'atUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
            'rosterHash': hashlib.sha256(json.dumps(providers, ensure_ascii=True, sort_keys=True).encode()).hexdigest(),
        }
        if enrich:
            summary.update(enriched=enriched, filledFields=filled_counts, backup=backup,
                verifiedFieldCoverage={field: sum(tag in verified and bool(text(verified[tag].get(field))) for tag in expected)
                    for field in sorted({field for source in sources.values() for field in source if not field.startswith('_')})})
        summary['report'] = private_report(config_path, 'hesabfa-providers', summary)
        emit(summary)
        if not summary['completed']:
            raise OperationError('Provider synchronization is incomplete; read the reported IDs before retrying.')


try:
    main()
except Exception as error:
    emit({'error': type(error).__name__, 'message': str(error) if isinstance(error, OperationError) else 'Operation failed; credentials suppressed.'})
    raise SystemExit(1)
