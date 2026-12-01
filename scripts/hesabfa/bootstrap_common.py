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
    def __init__(self, code, message=''):
        self.code = code
        # Expose only fixed diagnostic labels, never server-supplied text or field values.
        labels = ('نام', 'شهر', 'آدرس', 'موبایل', 'تلفن', 'ایمیل', 'کد ملی', 'تکراری', 'طول', 'حداکثر',
                  'اشتراک', 'محدودیت', 'نامعتبر', 'کاراکتر', 'تعداد', 'درخواست', 'حقیقی', 'حقوقی',
                  'length', 'duplicate', 'email', 'mobile', 'phone', 'city', 'address', 'name')
        hints = [label for label in labels if label in str(message).lower()]
        limits = re.findall(r'(?<!\d)\d{1,4}(?!\d)', str(message))
        super().__init__('Hesabfa rejected the request (code %s; hints=%s; constraintNumbers=%s).' % (code, ','.join(hints), ','.join(limits)))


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


def read_snapshot(database, data_source, options):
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
    return rows


def read_providers(database, data_source, options):
    rows = read_snapshot(database, data_source, options)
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
        if method not in ('contact/getContacts', 'contact/get', 'contact/save', 'setting/getFiscalYears',
                          'setting/GetCurrency', 'item/getItems', 'item/get', 'item/save', 'item/batchSave'):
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
            raise ApiError(code, result.get('ErrorMessage', ''))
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


