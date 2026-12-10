"""Private SSH provisioning helper. Read credentials from stdin, never arguments/logs."""
import json
import os
from pathlib import Path
import sys

payload = json.load(sys.stdin)
key = payload.get("apiKey", "")
if len(key) < 20 or any(character.isspace() or not character.isascii() for character in key):
    raise SystemExit("Invalid Gemini key format; configuration was not changed.")
path = Path("/opt/aio-finder/deploy/.env")
lines = path.read_text().splitlines()
updates = {"GEMINI_API_KEY": key, "GEMINI_MODEL": "gemini-3.5-flash-lite", "RAG_ENABLED": "true", "GEMINI_DAILY_REQUEST_LIMIT": "20"}
lines = [line for line in lines if line.split("=", 1)[0] not in updates]
temporary = path.with_suffix(".gemini-new")
descriptor = os.open(temporary, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
with os.fdopen(descriptor, "w") as output:
    output.write("\n".join(lines + [f"{name}={value}" for name, value in updates.items()]) + "\n")
os.replace(temporary, path)
print("Gemini credential saved privately. The agent will use it after deployment/restart; the key was not displayed.")
