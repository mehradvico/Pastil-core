"""Decrypt approved source fields only on the production host. Never return a key."""
import base64
import hashlib
import hmac
import json


def decrypt_provider_fields(container, config_path, providers, include_settlement):
    config = json.loads(config_path.read_text(encoding='utf-8-sig'))
    env = environment(container)
    encoded_key = env.get('PASTIL_BANKCARD_ENCRYPTION_KEY') or env.get('Security__BankCardEncryptionKey') or config.get('Security', {}).get('BankCardEncryptionKey')
    derived = None

    def decrypt(value):
        nonlocal derived
        value = value or ''
        if not value.startswith('enc:v1:'): return value
        try:
            if derived is None:
                master = base64.b64decode(encoded_key or '', validate=True)
                if len(master) != 32: raise ValueError()
                derived = hmac.new(master, b'pastil-sensitive-data-enc-v1', hashlib.sha256).digest()
            from cryptography.hazmat.primitives.ciphers.aead import AESGCM
            raw = base64.b64decode(value[7:], validate=True)
            if len(raw) < 28: raise ValueError()
            return AESGCM(derived).decrypt(raw[:12], raw[28:] + raw[12:28], None).decode('utf-8')
        except Exception:
            raise OperationError('Protected provider data could not be decrypted; no ciphertext will be exported.') from None

    for provider in providers:
        provider['_IncludeSettlement'] = include_settlement
        for field in ('NaturalCode', 'ApprovedNationalCode'):
            provider[field] = decrypt(provider.get(field))
        if include_settlement:
            provider['ApprovedCardNumber'] = decrypt(provider.get('ApprovedCardNumber'))
            provider['ApprovedIban'] = decrypt(provider.get('ApprovedIban'))
            cards = json.loads(provider.get('CardsJson') or '[]')
            for card in cards:
                for field in ('CardNumber', 'Iban'): card[field] = decrypt(card.get(field))
            provider['CardsJson'] = json.dumps(cards, ensure_ascii=False)
        else:
            provider['ApprovedCardNumber'] = ''
            provider['ApprovedIban'] = ''
            provider['CardsJson'] = '[]'
