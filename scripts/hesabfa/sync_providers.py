"""Server-side bootstrap: verified provider snapshot + idempotent Hesabfa Contact creation.

Executed over the existing SSH deployment channel by Sync-HesabfaProviders.ps1.
Hesabfa credentials are read on the server, never passed on the command line or logged.
"""
import base64
import datetime
import fcntl
import hashlib
import json
import os
import pathlib
import re
import subprocess
import sys
import time
import urllib.error
import urllib.request
import uuid


class OperationError(Exception):
    pass


class ApiError(OperationError):
    def __init__(self, code):
        self.code = code
        super().__init__('Hesabfa rejected the request (code %s).' % code)


def emit(value):
    print(json.dumps(value, ensure_ascii=True), flush=True)


def command(args, timeout=45):
    result = subprocess.run(args, capture_output=True, text=True, timeout=timeout)
    if result.returncode:
        raise OperationError('Server command failed: ' + args[0] + '; credentials suppressed.')
    return result.stdout


def environment(container):
    return dict(line.split('=', 1) for line in container['Config'].get('Env', []) if '=' in line)


def settings_for(container):
    sources = [m['Source'] for m in container.get('Mounts', []) if m.get('Destination') == '/app/appsettings.Production.json']
    if len(sources) != 1:
        raise OperationError('Expected one mounted production configuration file.')
    config_path = pathlib.Path(sources[0]).resolve()
    config = json.loads(config_path.read_text(encoding='utf-8-sig'))
    env = environment(container)
    result = dict(config.get('Hesabfa') or {})
    for key, value in env.items():
        if key.startswith('Hesabfa__'):
            result[key[len('Hesabfa__'):]] = value
    connection = env.get('PASTIL_API_CONNECTION') or env.get('connection') or config.get('connection')
    if not connection:
        raise OperationError('The production database connection is not configured.')
    match = re.search(r'(?:^|;)\s*(?:Database|Initial Catalog)\s*=\s*([^;]+)', connection, re.I)
    database = match.group(1).strip().strip('"\'') if match else ''
    if not re.fullmatch(r'[A-Za-z0-9_\-]+', database):
        raise OperationError('Cannot safely identify the configured production database.')
    if str(result.get('Enabled', '')).lower() != 'true' or not result.get('ApiKey') or not result.get('LoginToken'):
        raise OperationError('Hesabfa is not configured on the production API.')
    if str(result.get('AutoSync', '')).lower() != 'false':
        raise OperationError('Keep financial AutoSync disabled while bootstrapping providers.')
    source_match = re.search(r'(?:^|;)\s*(?:Server|Data Source)\s*=\s*([^;]+)', connection, re.I)
    data_source = source_match.group(1).strip().strip('"\'') if source_match else ''
    if not data_source:
        raise OperationError('Cannot identify the production database endpoint.')
    return result, database, data_source, config_path


def read_providers(database, data_source, options):
    def endpoint(value):
        return re.sub(r'^tcp:', '', str(value).strip().lower())
    if endpoint(options.get('sourceDataSource', '')) != endpoint(data_source) or options.get('sourceDatabase', '').lower() != database.lower():
        raise OperationError('The roster database does not match the running production API; no contacts were written.')
    read_at = datetime.datetime.fromisoformat(options.get('sourceReadAtUtc', '').replace('Z', '+00:00'))
    age = (datetime.datetime.now(datetime.timezone.utc) - read_at).total_seconds()
    if age < -60 or age > 600:
        raise OperationError('The production provider snapshot is stale; read it again.')
    rows = options.get('providers')
    if not isinstance(rows, list):
        raise OperationError('The provider roster must be an explicit list.')
    seen = set()
    for row in rows:
        provider_id = row.get('ProviderId')
        if not isinstance(provider_id, int) or provider_id <= 0 or provider_id in seen:
            raise OperationError('The provider roster contains invalid or duplicate IDs.')
        seen.add(provider_id)
        name = (row.get('Name') or '').strip() or ('طرف حساب پاستیل provider:' + str(provider_id))
        row['Name'] = name[:150]
    return rows


class Hesabfa:
    def __init__(self, settings):
        self.settings = settings
        self.next_request = 0.0

    def call(self, method, parameters=None, request_id=None):
        if method not in ('contact/getContacts', 'contact/get', 'contact/save', 'setting/getFiscalYears'):
            raise OperationError('Unsupported bootstrap operation.')
        payload = dict(parameters or {})
        payload.update(apiKey=self.settings['ApiKey'], loginToken=self.settings['LoginToken'], yearId=int(self.settings['YearId']))
        if request_id:
            payload['requestUniqueId'] = str(request_id)
        delay = self.next_request - time.monotonic()
        if delay > 0:
            time.sleep(delay)
        data = json.dumps(payload, ensure_ascii=False).encode('utf-8')
        request = urllib.request.Request('https://api.hesabfa.com/v1/' + method, data=data,
                                         headers={'Content-Type': 'application/json'}, method='POST')
        try:
            # Do not follow redirects with credentials in the POST body.
            opener = urllib.request.build_opener(NoRedirect())
            with opener.open(request, timeout=30) as response:
                result = json.load(response)
        except Exception:
            raise OperationError('No verified Hesabfa response; reconcile by tag before retrying.') from None
        finally:
            self.next_request = time.monotonic() + 0.7
        if not isinstance(result, dict) or 'Success' not in result:
            raise OperationError('Hesabfa returned an unexpected response envelope.')
        if result.get('Success') is not True:
            code = result.get('ErrorCode', 0)
            if code == 101:
                self.next_request = time.monotonic() + 11
            raise ApiError(code)
        return result.get('Result')

    def read(self, method, parameters=None):
        for attempt in range(3):
            try:
                return self.call(method, parameters)
            except ApiError as error:
                if error.code != 101 or attempt == 2:
                    raise
                emit({'rateLimitCooldownSeconds': 11})

    def contacts(self, prefix, exact=False):
        result = []
        skip = 0
        while True:
            page = self.read('contact/getContacts', {'queryInfo': {
                'take': 100, 'skip': skip, 'sortBy': 'Code', 'sortDesc': False,
                'filters': [{'property': 'Tag', 'operator': '=' if exact else '?*', 'value': prefix}],
            }})
            rows = page.get('List', [])
            for row in rows:
                tag = str(row.get('Tag') or '')
                if (exact and tag != prefix) or (not exact and not tag.startswith(prefix)):
                    raise OperationError('Hesabfa contact filtering did not match the requested tag.')
            result.extend(rows)
            skip += len(rows)
            if skip >= int(page.get('FilteredCount', 0)):
                return result
            if not rows or skip > 100000:
                raise OperationError('Hesabfa contact pagination did not complete safely.')


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, msg, headers, newurl):
        return None


def index_contacts(rows):
    result = {}
    for row in rows:
        tag = str(row.get('Tag') or '')
        if tag in result or not str(row.get('Code') or '').strip():
            raise OperationError('Duplicate provider tag or missing accounting code in Hesabfa; no guessing is allowed.')
        result[tag] = row
    return result


def private_report(config_path, prefix, value):
    directory = config_path.parent / 'private-config-backups'
    directory.mkdir(mode=0o700, exist_ok=True)
    os.chmod(directory, 0o700)
    stamp = datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%SZ')
    path = directory / (prefix + '-' + stamp + '-' + uuid.uuid4().hex[:8] + '.json')
    descriptor = os.open(str(path), os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    with os.fdopen(descriptor, 'w', encoding='utf-8') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
    return str(path)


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
    except (OperationError, ValueError):
        # Read the existing Code after an uncertain write; never create another contact.
        saved = api.read('contact/get', {'code': code})
        try:
            verify(saved, current, payload, changes)
        except ValueError as error:
            raise OperationError(str(error)) from None
    return current, payload, changes


def main():
    options = json.loads(base64.b64decode(sys.stdin.buffer.readline()))
    apply = options.get('apply') is True
    enrich = options.get('enrich') is True
    container = json.loads(command(['docker', 'inspect', 'pastil-api-container']))[0]
    settings, database, data_source, config_path = settings_for(container)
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
            'sample': [{'providerId': row['ProviderId'], 'name': row['Name']} for row in providers[:5]],
            'financialAutoSync': False,
        }
        if enrich:
            preview['enrich'] = True
            preview['contactsToEnrich'] = sum(bool(fields) for fields in plans.values())
            preview['sourceFieldCoverage'] = {field: sum(field in source for source in sources.values())
                for field in sorted({field for source in sources.values() for field in source})}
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
                    contact.update({camel(field): value for field, value in sources[tag].items()})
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
                    emit({'deferredProviderId': provider['ProviderId'], 'reason': str(error)})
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
            'sampleContacts': [{'providerId': provider['ProviderId'], 'name': verified[tag].get('Name'),
                                'code': verified[tag]['Code']} for tag, provider in list(expected.items())[:5] if tag in verified],
            'atUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
            'rosterHash': hashlib.sha256(json.dumps(providers, ensure_ascii=True, sort_keys=True).encode()).hexdigest(),
        }
        if enrich:
            summary.update(enriched=enriched, filledFields=filled_counts, backup=backup,
                verifiedFieldCoverage={field: sum(tag in verified and bool(text(verified[tag].get(field))) for tag in expected)
                    for field in sorted({field for source in sources.values() for field in source})})
        summary['report'] = private_report(config_path, 'hesabfa-providers', summary)
        emit(summary)
        if not summary['completed']:
            raise OperationError('Provider synchronization is incomplete; read the reported IDs before retrying.')


try:
    main()
except Exception as error:
    emit({'error': type(error).__name__, 'message': str(error) if isinstance(error, OperationError) else 'Operation failed; credentials suppressed.'})
    raise SystemExit(1)
