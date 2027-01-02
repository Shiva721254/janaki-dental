"""Prints the login request for the owner created by bootstrap-owner.sh (synthetic CI check only)."""
import base64
import hashlib
import hmac
import json
import os
import struct
import sys
import time


def totp(secret: str) -> str:
    key = base64.b32decode(secret + "=" * (-len(secret) % 8))
    digest = hmac.new(key, struct.pack(">Q", int(time.time()) // 30), hashlib.sha256).digest()
    offset = digest[-1] & 0x0F
    value = struct.unpack(">I", digest[offset:offset + 4])[0] & 0x7FFFFFFF
    return f"{value % 1_000_000:06d}"


with open(sys.argv[1], encoding="utf-8") as source:
    # bootstrap-owner.sh prints a reminder after the JSON, so read only the first value.
    created, _ = json.JSONDecoder().raw_decode(source.read())

print(json.dumps({
    "username": os.environ["OWNER_USERNAME"],
    "password": os.environ["OWNER_INITIAL_PASSWORD"],
    "mfaCode": totp(created["owner"]["totpSecretBase32"]),
    "deviceId": created["initialDevice"]["deviceId"],
    "deviceCredential": created["initialDevice"]["deviceCredential"],
}))
