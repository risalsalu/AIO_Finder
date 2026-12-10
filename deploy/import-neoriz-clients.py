#!/usr/bin/env python3
"""Idempotently imports the Neoriz Solutions WhatsApp inquiry leads via POST /api/lead/manual."""

import json
import os
import sys
import urllib.error
import urllib.request
from pathlib import Path

BASE_URL = os.environ.get("AIO_BASE_URL", "https://finder.neorizsolutions.com").rstrip("/")

CLIENTS = [
    {"name": "Babin Beyine", "phone": "+919958837736", "category": "Website Development", "tags": "whatsapp;website-offer", "notes": "WhatsApp inquiry: asked about lifetime free hosting on Website Development (Rs 3,499 - 9,999)."},
    {"name": "Arlin", "phone": "+919495288638", "category": "Website Development", "tags": "whatsapp;consultation", "notes": "WhatsApp inquiry: requested consultation booking for Website Development."},
    {"name": "Rs", "phone": "+917736361739", "category": "General Inquiry", "tags": "whatsapp", "notes": "WhatsApp inbound inquiry."},
    {"name": "uthaman k kuttan", "phone": "+918089492610", "category": "General Inquiry", "tags": "whatsapp;human-support", "notes": "WhatsApp inquiry handled in Human Support."},
    {"name": "Royara International", "phone": "+971567431911", "category": "Website Development", "tags": "whatsapp;website-offer", "notes": "WhatsApp inquiry: interested in Year-End Website Offer."},
    {"name": "Ashfaque", "phone": "+919946832484", "category": "General Inquiry", "tags": "whatsapp", "notes": "WhatsApp inbound inquiry."},
    {"name": "ARAVIND BHASKAR", "phone": "+919947571571", "category": "Website Development", "tags": "whatsapp;website-offer", "notes": "WhatsApp inquiry: interested in Year-End Website Offer."},
    {"name": "Mark", "phone": "+12892980537", "category": "Website Development", "tags": "whatsapp;website-offer", "notes": "WhatsApp inquiry: interested in Year-End Website Offer (Website Development)."},
    {"name": "Godwin Xavier", "phone": "+919349850550", "category": "General Inquiry", "tags": "whatsapp", "notes": "WhatsApp inbound inquiry."},
    {"name": "Laiha and Laiba", "phone": "+919400959542", "category": "Website Development", "tags": "whatsapp;website-offer", "notes": "WhatsApp inquiry: interested in Year-End Website Offer."},
    {"name": "Saran V S", "phone": "+918848652475", "category": "Website Development", "tags": "whatsapp;website-offer", "notes": "WhatsApp inquiry: interested in Year-End Website Offer."},
    {"name": "Elastoflex", "phone": "+918089241642", "category": "Website Development", "tags": "whatsapp;website-offer", "notes": "WhatsApp inquiry: asked about business type for Website Development."},
    {"name": "Mālik", "phone": "+917907923443", "category": "General Inquiry", "tags": "whatsapp", "notes": "WhatsApp inbound inquiry."},
]


def load_credentials() -> tuple[str, str]:
    email = os.environ.get("AIO_EMAIL")
    password = os.environ.get("AIO_PASSWORD")
    if email and password:
        return email, password
    cred_file = Path(".local-agent/deployment/production-admin.json")
    if cred_file.exists():
        data = json.loads(cred_file.read_text(encoding="utf-8"))
        return data.get("email", "admin@aifinder.com"), data["password"]
    raise SystemExit("Set AIO_EMAIL and AIO_PASSWORD environment variables (or run from repo root with .local-agent/deployment/production-admin.json).")


def api_call(method: str, path: str, body: dict | None = None, token: str | None = None) -> dict | list:
    headers = {"Content-Type": "application/json", "X-Company-Id": "neoriz"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(f"{BASE_URL}{path}", data=data, headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=30) as resp:
        return json.loads(resp.read().decode("utf-8"))


def main() -> int:
    email, password = load_credentials()
    try:
        auth = api_call("POST", "/api/auth/login", {"email": email, "password": password})
    except urllib.error.HTTPError as exc:
        if email != "admin@aifinder.com" and exc.code == 401:
            auth = api_call("POST", "/api/auth/login", {"email": "admin@aifinder.com", "password": password})
        else:
            raise
    token = auth["accessToken"]

    existing = api_call("GET", "/api/lead?pageSize=200", token=token)
    existing_phones = {
        (item.get("business", {}).get("phone") or "").strip()
        for item in existing
    }
    existing_names = {
        (item.get("business", {}).get("name") or "").strip().lower()
        for item in existing
    }

    added = 0
    skipped = 0
    for client in CLIENTS:
        if client["phone"] in existing_phones or client["name"].lower() in existing_names:
            print(f"SKIP: {client['name']} ({client['phone']}) already in Neoriz CRM")
            skipped += 1
            continue
        api_call(
            "POST",
            "/api/lead/manual",
            {
                "name": client["name"],
                "phone": client["phone"],
                "category": client["category"],
                "status": 0,  # New Lead
                "tags": client["tags"],
                "notes": client["notes"],
            },
            token=token,
        )
        print(f"ADDED: {client['name']} ({client['phone']})")
        added += 1

    print(f"\nDone. Added: {added}, Skipped: {skipped}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
