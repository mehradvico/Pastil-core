"""Provider field projection and preserve/fill contact merge; no I/O or credentials."""
import json
import re

NOTE_START = '— مشخصات ارائه‌دهنده پاستیل —'
NOTE_END = '— پایان مشخصات پاستیل —'


def bank_card(value):
    value = re.sub(r'[\s\-]', '', digits(value))
    if len(value) != 16 or not value.isascii() or not value.isdigit() or len(set(value)) < 2: return ''
    parts = [int(c) * (2 if i % 2 == 0 else 1) for i, c in enumerate(value)]
    return value if sum(n - 9 if n > 9 else n for n in parts) % 10 == 0 else ''


def bank_iban(value):
    value = re.sub(r'[\s\-]', '', digits(value).upper())
    if not value.startswith('IR'): value = 'IR' + value
    if not re.fullmatch(r'IR[0-9]{24}', value): return ''
    return value if int(value[4:] + '1827' + value[2:4]) % 97 == 1 else ''


def managed_block(names, accounts):
    lines = []
    names = sorted({text(name) for name in names if text(name)}, key=lambda value: value.encode('utf-16-be'))
    if names: lines.append('فروشگاه‌ها و مراکز: ' + ' | '.join(names))
    seen = set()
    for account in accounts:
        card, iban = bank_card(account.get('CardNumber')), bank_iban(account.get('Iban'))
        if (not card and not iban) or (card, iban) in seen: continue
        seen.add((card, iban))
        fields = [('بانک: ' + text(account.get('BankName'))) if text(account.get('BankName')) else '',
                  ('صاحب حساب: ' + text(account.get('Holder'))) if text(account.get('Holder')) else '',
                  ('کارت: ' + card) if card else '', ('شبا: ' + iban) if iban else '']
        lines.append('تسویه تأییدشده — ' + ' | '.join(value for value in fields if value))
    return (NOTE_START + '\n' + '\n'.join(lines) + '\n' + NOTE_END if lines else ''), len(seen)


def merge_note(original, block):
    original = '' if original is None else str(original)
    if not block: return original
    if NOTE_START not in original and NOTE_END not in original:
        return original + ('\n\n' if original else '') + block
    if original.count(NOTE_START) != 1 or original.count(NOTE_END) != 1 or original.index(NOTE_END) < original.index(NOTE_START):
        raise ValueError('The existing Pastil provider note block needs manual reconciliation.')
    start, end = original.index(NOTE_START), original.index(NOTE_END) + len(NOTE_END)
    return original[:start] + block + original[end:]

WRITABLE = (
    'Code','Name','Company','FirstName','LastName','ContactType','NationalCode','EconomicCode',
    'RegistrationNumber','Title','Address','Country','City','State','PostalCode','Phone','Fax','Mobile',
    'Email','Website','BirthDate','WeddingDate','MembershipDate','Note','BranchCode','IsShareHolder','IsCustomer',
    'IsVendor','IsEmployee','SharePercent','ContactCredit','Tag','TaxType','Active','NodeFamily',
)


def text(value):
    if value is None:
        return ''
    return str(value).strip()


def first(*values):
    return next((text(value) for value in values if text(value)), '')


def digits(value):
    return text(value).translate(str.maketrans('۰۱۲۳۴۵۶۷۸۹٠١٢٣٤٥٦٧٨٩', '01234567890123456789'))


def national(value, length):
    value = digits(value)
    return value if len(value) == length and all('0' <= c <= '9' for c in value) and len(set(value)) > 1 else ''


def agree(rows, field):
    values = {text(row.get(field)) for row in rows if text(row.get(field))}
    return next(iter(values)) if len(values) == 1 else ''


def profile(provider):
    businesses = json.loads(provider.get('BusinessesJson') or '[]')
    legal = text(provider.get('ApplicantType')).lower() == 'legal'
    natural_type = text(provider.get('ApplicantType')).lower() == 'natural'
    result = {
        'FirstName': first(provider.get('FirstName'), provider.get('ApprovedFirstName')),
        'LastName': first(provider.get('LastName'), provider.get('ApprovedLastName')),
        'Mobile': digits(provider.get('Mobile')),
        'Email': first(provider.get('Email'), agree(businesses, 'Email')),
        'NationalCode': national(provider.get('CompanyNationalId'), 11) if legal else first(
            national(provider.get('NaturalCode'), 10), national(provider.get('ApprovedNationalCode'), 10) if natural_type else ''),
        # Hesabfa infers a legal person from Company. A venue/trade name is not a registered company.
        'Company': text(provider.get('CompanyName')) if legal else '',
        'Phone': first(provider.get('BusinessPhone'), agree(businesses, 'Phone')),
        'Address': first(provider.get('BusinessAddress'), agree(businesses, 'Address')),
    }
    if text(provider.get('ApprovedCity')):
        result.update(City=text(provider.get('ApprovedCity')), State=text(provider.get('ApprovedState')), Country=text(provider.get('ApprovedCountry')))
        if not text(provider.get('BusinessAddress')) and any(text(row.get('Address')) and text(row.get('City'))
                and text(row.get('City')) != result['City'] for row in businesses):
            result['Address'] = ''
    else:
        locations = {(text(row.get('City')), text(row.get('State')), text(row.get('Country')))
                     for row in businesses if text(row.get('City'))}
        if len(locations) == 1:
            city, state, country = next(iter(locations))
            result.update(City=city, State=state, Country=country)
    result = {key: text(value) for key, value in result.items() if text(value)}
    address = result.get('Address', '')
    if len(address.encode('utf-16-le')) // 2 > 250:
        prefix = ''
        units = 0
        for character in address:
            width = len(character.encode('utf-16-le')) // 2
            if units + width > 249: break
            prefix += character
            units += width
        result['Address'] = prefix.rstrip() + '…'
        result['Note'] = 'آدرس کامل پاستیل: ' + address
    if legal or natural_type:
        result['ContactType'] = 2 if legal else 1
    names = sorted({text(row.get('Name')) for row in businesses if text(row.get('Name'))}
                   | ({text(provider.get('BusinessName'))} if text(provider.get('BusinessName')) else set()), key=lambda value: value.encode('utf-16-be'))
    if len(names) == 1: result['Title'] = names[0]
    accounts = json.loads(provider.get('CardsJson') or '[]')
    accounts.append({'CardNumber': provider.get('ApprovedCardNumber'), 'Iban': provider.get('ApprovedIban')})
    result['_ManagedNote'], result['_BankRecords'] = managed_block(names, accounts)
    result['_PreserveManagedNote'] = not provider.get('_IncludeSettlement')
    return result


def camel(value):
    return value[0].lower() + value[1:]


def fill_missing(existing, source):
    payload = {camel(key): existing[key] for key in WRITABLE if key in existing
               and not (key.endswith('Date') and not text(existing[key]))}
    if not text(payload.get('email')) and text(existing.get('ContactEmail')):
        payload['email'] = existing['ContactEmail']
    changes = []
    current_city = text(existing.get('City'))
    compatible_location = not current_city or current_city == text(source.get('City'))
    for field, value in source.items():
        if field.startswith('_'): continue
        if field == 'ContactType':
            if text(existing.get(field)) in ('', '0'):
                payload[camel(field)] = value
                changes.append(field)
            continue
        if field in ('Address', 'Note', 'State', 'Country') and not compatible_location:
            continue
        if field == 'Company' and (source.get('ContactType') != 2 or text(existing.get('ContactType')) == '1'):
            continue
        if field == 'NationalCode' and source.get('ContactType') and text(existing.get('ContactType')) not in ('', '0', str(source['ContactType'])):
            continue
        current = first(existing.get('Email'), existing.get('ContactEmail')) if field == 'Email' else text(existing.get(field))
        if not current and text(value):
            payload[camel(field)] = value
            changes.append(field)
    note = payload.get('note')
    merged = (str(note) if note is not None else '') if source.get('_PreserveManagedNote') and NOTE_START in str(note or '') else merge_note(note, source.get('_ManagedNote'))
    if merged != ('' if note is None else str(note)):
        payload['note'] = merged
        if 'Note' not in changes: changes.append('Note')
    return payload, changes


def create_profile_fields(source):
    result = {camel(field): value for field, value in source.items() if not field.startswith('_')}
    note = merge_note(result.get('note'), source.get('_ManagedNote'))
    if note: result['note'] = note
    return result


def verify(saved, original, payload, changes):
    if text(saved.get('Code')) != text(original.get('Code')) or text(saved.get('Tag')) != text(original.get('Tag')):
        raise ValueError('Saved contact identity did not match the original.')
    for field in changes:
        if text(saved.get(field)) != text(payload.get(camel(field))):
            raise ValueError('Hesabfa did not retain enriched field: ' + field)
    for field in WRITABLE:
        if field not in changes and text(original.get(field)) and text(saved.get(field)) != text(original.get(field)):
            raise ValueError('An existing contact field changed during enrichment: ' + field)
