"""Inspect the Tipax packaging catalog or register Pastil's callback for one account."""

import argparse
import getpass
import json
import os
import sys
from urllib.error import HTTPError, URLError
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener


PRODUCTION_API = "https://omapi.tipax.ir"
PRODUCTION_TOKEN = "https://igtgatewayapi.tipax.ir/Token"


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def https_url(value):
    parts = urlsplit(value)
    if parts.scheme != "https" or not parts.hostname or parts.username or parts.password:
        raise ValueError("A full HTTPS URL is required.")
    return value


def request(method, url, token=None, body=None):
    headers = {"Accept": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    payload = None
    if body is not None:
        payload = json.dumps(body).encode()
        headers["Content-Type"] = "application/json"
    req = Request(https_url(url), data=payload, headers=headers, method=method)
    with build_opener(NoRedirect()).open(req, timeout=20) as response:
        result = json.load(response)
    if isinstance(result, dict) and result.get("isSuccess") is False:
        raise ValueError("Tipax rejected the request. Check account access and configuration.")
    return result


def records(result):
    if isinstance(result, list):
        return result
    if isinstance(result, dict):
        if "id" in result:
            return [result]
        for key in ("data", "result", "items", "list"):
            if key in result:
                if result[key] is None and (result.get("totalItemCount") == 0 or
                                             result.get("isSuccess") is True):
                    return []
                return records(result[key])
    raise ValueError("Unrecognized Tipax list response. No account changes were made.")


def get_access_token(manage_webhook):
    username = os.getenv("PASTIL_SHIPPING_TIPAX_USERNAME") or input("eTipax username: ")
    password = os.getenv("PASTIL_SHIPPING_TIPAX_PASSWORD") or getpass.getpass("eTipax password: ")
    credentials = {"username": username, "password": password}
    if manage_webhook:
        credentials["apiKey"] = os.getenv("PASTIL_SHIPPING_TIPAX_API_KEY") or getpass.getpass("eTipax business API key: ")
        token_url = PRODUCTION_API + "/api/OM/v3/Account/token"
    else:
        credentials["grant_type"] = "password"
        token_url = PRODUCTION_TOKEN
    result = request("POST", token_url, body=credentials)
    data = result.get("data") or result
    token = data.get("access_token") or data.get("accessToken")
    if not isinstance(token, str) or not token.strip():
        raise ValueError("The token response did not contain an access token.")
    return token


def show_catalog(base, token):
    for endpoint in ("PackingType/GetPackTypes", "PackingType/GetPackagingContents",
                     "PackingType/GetPackingTypes", "ParcelStatus"):
        print(endpoint)
        result = request("GET", base + "/api/OM/v4/" + endpoint, token)
        for row in records(result):
            print(json.dumps({key: row[key] for key in ("id", "title", "packType") if key in row},
                             ensure_ascii=False))


def register_webhook(base, token, update):
    callback = https_url(os.environ["PASTIL_SHIPPING_TIPAX_CALLBACK_URL"])
    secret = os.environ["PASTIL_SHIPPING_TIPAX_WEBHOOK_SECRET"].strip()
    if not secret:
        raise ValueError("Set the callback bearer secret first.")
    endpoint = base + "/api/OM/v3/CustomerWebhook"
    try:
        registered = records(request("GET", endpoint, token))
    except HTTPError as error:
        if error.code != 404:
            raise
        registered = []
    existing = [row for row in registered if row.get("url") == callback]
    if registered and not existing:
        raise ValueError("The account has a different callback URL. Review the registered integration before changing it.")
    if len(existing) > 1:
        raise ValueError("More than one webhook matches this URL. Reconcile them in the eTipax account.")
    if existing and (not existing[0].get("id") or existing[0].get("isActive") is False):
        raise ValueError("Existing webhook has no usable active ID. Review it in the eTipax account.")
    if existing and not update:
        print("Callback URL already registered. Use --update to refresh its authentication header.")
        return
    request("PUT" if existing else "POST", endpoint, token, {
        "id": existing[0]["id"] if existing else 0,
        "url": callback,
        "headers": [{"key": "Authorization", "value": "Bearer " + secret}],
    })
    print("Tipax accepted the webhook configuration.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    actions = parser.add_subparsers(dest="action", required=True)
    actions.add_parser("catalog")
    webhook = actions.add_parser("register-webhook")
    webhook.add_argument("--update", action="store_true", help="update the headers on an existing callback")
    args = parser.parse_args()
    base = (os.getenv("PASTIL_SHIPPING_TIPAX_BASE_URL") or PRODUCTION_API).rstrip("/")
    token_url = os.getenv("PASTIL_SHIPPING_TIPAX_TOKEN_URL") or PRODUCTION_TOKEN
    if base != PRODUCTION_API or token_url != PRODUCTION_TOKEN:
        raise ValueError("Use the official production Tipax API and token URLs for this account tool.")
    token = get_access_token(manage_webhook=args.action == "register-webhook")
    if args.action == "catalog":
        show_catalog(base, token)
    else:
        register_webhook(base, token, args.update)


if __name__ == "__main__":
    try:
        main()
    except HTTPError as error:
        sys.exit(f"Tipax returned HTTP {error.code}.")
    except (URLError, TimeoutError):
        sys.exit("Tipax could not be reached. Check the account before repeating a webhook update.")
    except (KeyError, ValueError) as error:
        sys.exit(str(error))
