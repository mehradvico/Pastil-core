"""Provider field projection and preserve/fill contact merge; no I/O or credentials."""
import json

WRITABLE = (
    'Code','Name','Company','FirstName','LastName','ContactType','NationalCode','EconomicCode',
    'RegistrationNumber','Title','Address','Country','City','State','PostalCode','Phone','Fax','Mobile',
    'Email','Website','BirthDate','WeddingDate','MembershipDate','Note','IsShareHolder','IsCustomer',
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
        'Company': first(provider.get('CompanyName') if legal else '', provider.get('BusinessName'), agree(businesses, 'Name')),
        'Phone': first(provider.get('BusinessPhone'), agree(businesses, 'Phone')),
        'Address': first(provider.get('BusinessAddress'), agree(businesses, 'Address')),
    }
    if text(provider.get('ApprovedCity')):
        result.update(City=text(provider.get('ApprovedCity')), State=text(provider.get('ApprovedState')), Country=text(provider.get('ApprovedCountry')))
    else:
        locations = {(text(row.get('City')), text(row.get('State')), text(row.get('Country')))
                     for row in businesses if text(row.get('City'))}
        if len(locations) == 1:
            city, state, country = next(iter(locations))
            result.update(City=city, State=state, Country=country)
    result = {key: text(value) for key, value in result.items() if text(value)}
    if legal or natural_type:
        result['ContactType'] = 2 if legal else 1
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
        if field == 'ContactType':
            if text(existing.get(field)) in ('', '0'):
                payload[camel(field)] = value
                changes.append(field)
            continue
        if field in ('State', 'Country') and not compatible_location:
            continue
        if field == 'NationalCode' and source.get('ContactType') and text(existing.get('ContactType')) not in ('', '0', str(source['ContactType'])):
            continue
        current = first(existing.get('Email'), existing.get('ContactEmail')) if field == 'Email' else text(existing.get(field))
        if not current and text(value):
            payload[camel(field)] = value
            changes.append(field)
    return payload, changes


def verify(saved, original, payload, changes):
    if text(saved.get('Code')) != text(original.get('Code')) or text(saved.get('Tag')) != text(original.get('Tag')):
        raise ValueError('Saved contact identity did not match the original.')
    for field in changes:
        if text(saved.get(field)) != text(payload.get(camel(field))):
            raise ValueError('Hesabfa did not retain enriched field: ' + field)
    for field in WRITABLE:
        if field not in changes and text(original.get(field)) and text(saved.get(field)) != text(original.get(field)):
            raise ValueError('An existing contact field changed during enrichment: ' + field)
