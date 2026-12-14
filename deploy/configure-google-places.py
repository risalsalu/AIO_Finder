"""Configure verification-only Places access from stdin; never print credentials."""
import fcntl
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.request

try:
    payload = json.load(sys.stdin)
except (ValueError, UnicodeError):
    raise SystemExit('Could not read the key. No live configuration was changed.')
key = payload.get('apiKey', '') if isinstance(payload, dict) else ''
if not isinstance(key, str) or not re.fullmatch(r'[A-Za-z0-9_-]{25,150}', key):
    raise SystemExit('Invalid key format. No live configuration was changed.')

# Run from the server so IP restrictions are tested against the actual caller.
request = urllib.request.Request('https://places.googleapis.com/v1/places:searchText',
    data=json.dumps({'textQuery': 'Google Mumbai India', 'pageSize': 1}).encode(),
    headers={'Content-Type': 'application/json', 'X-Goog-Api-Key': key,
        'X-Goog-FieldMask': 'places.displayName,places.location,places.businessStatus,places.internationalPhoneNumber,places.websiteUri,places.googleMapsUri'})
try:
    with urllib.request.urlopen(request, timeout=20) as response:
        data = json.loads(response.read(65537))
    if not isinstance(data, dict):
        raise ValueError()
except urllib.error.HTTPError as error:
    raise SystemExit(f'Google Places verification preflight returned HTTP {error.code}. Check Places API (New), billing and the server IP restriction. No live configuration was changed.') from None
except (OSError, ValueError):
    raise SystemExit('Google Places preflight did not complete. No live configuration was changed.') from None
print('PASS Places API (New) accepts the required verification fields from the live server. Key was not displayed.', flush=True)

root = Path('/opt/aio-finder')
os.chdir(root / 'deploy')
locks = [open('/opt/aio-release.lock', 'w'), open('.deploy.lock', 'w')]
for lock in locks:
    fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
dc = ['docker', 'compose', '--env-file', '.env', '-f', 'compose.yml']
stamp = 'google-places-' + str(time.time_ns())
stage = root / 'deploy/state' / stamp
stage.mkdir(mode=0o700)
source = root / 'backend/src/LocalLeadAi.Api/Services/DailyEvidenceSource.cs'
old_source = source.read_bytes()
old_env = Path('.env').read_bytes()
old_compose = Path('compose.yml').read_bytes()
for filename, contents in [('source.cs', old_source), ('previous.env', old_env), ('compose.yml', old_compose)]:
    fd = os.open(stage / filename, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    with os.fdopen(fd, 'wb') as output:
        output.write(contents)
candidate_source = old_source.decode()
old_line = 'var key = config["Google:ApiKey"];'
new_line = 'var key = config["Google:VerificationApiKey"];\n        if (string.IsNullOrWhiteSpace(key)) key = config["Google:ApiKey"];'
if new_line not in candidate_source:
    if candidate_source.count(old_line) != 1:
        raise SystemExit('Live verifier source changed. Configuration was not activated; review the source first.')
    candidate_source = candidate_source.replace(old_line, new_line)
shutil.copytree(root / 'backend', stage / 'backend', ignore=shutil.ignore_patterns('bin', 'obj', 'logs', 'TestResults', '.env*'))
(stage / 'backend/src/LocalLeadAi.Api/Services/DailyEvidenceSource.cs').write_text(candidate_source)
(stage / '.dockerignore').write_text('*\n!Dockerfile\n!backend/\n!backend/**\n')
cid = subprocess.check_output(dc + ['ps', '-q', 'api'], text=True).strip()
info = json.loads(subprocess.check_output(['docker', 'inspect', cid]))[0]
image = info['Config']['Image']
backup = 'aio-finder-api:' + stamp + '-rollback'
candidate = 'aio-finder-api:' + stamp
subprocess.run(['docker', 'tag', info['Image'], backup], check=True)
(stage / 'Dockerfile').write_text('FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build\nWORKDIR /src\nCOPY backend/ backend/\n'
    'RUN dotnet publish backend/src/LocalLeadAi.Api/LocalLeadAi.Api.csproj -c Release -o /out\n'
    f'FROM {backup}\nCOPY --from=build /out /app/\n')
subprocess.run(['docker', 'build', '-t', candidate, str(stage)], check=True)

def private_write(path, contents):
    temporary = path.with_name(path.name + '.' + stamp + '.tmp')
    fd = os.open(temporary, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    with os.fdopen(fd, 'wb') as output:
        output.write(contents)
    os.replace(temporary, path)

compose_text = old_compose.decode()
setting = '      Google__VerificationApiKey: ${GOOGLE_PLACES_VERIFICATION_API_KEY:-}'
if setting not in compose_text:
    anchor = '      Google__ApiKey: ${GOOGLE_PLACES_API_KEY:-}'
    if compose_text.count(anchor) != 1:
        raise SystemExit('Live Compose structure changed. No live configuration was changed.')
    compose_text = compose_text.replace(anchor, anchor + '\n' + setting)
lines = [line for line in old_env.decode().splitlines() if not line.startswith('GOOGLE_PLACES_VERIFICATION_API_KEY=')]
lines.append('GOOGLE_PLACES_VERIFICATION_API_KEY=' + key)
try:
    private_write(root / 'deploy/.env', ('\n'.join(lines) + '\n').encode())
    private_write(root / 'deploy/compose.yml', compose_text.encode())
    source.write_text(candidate_source)
    subprocess.run(dc + ['config', '--quiet'], check=True)
    subprocess.run(['docker', 'tag', candidate, image], check=True)
    subprocess.run(dc + ['up', '-d', '--no-deps', '--no-build', '--force-recreate', '--wait', '--wait-timeout', '120', 'api', 'agent', 'web'], check=True)
except BaseException:
    private_write(root / 'deploy/.env', old_env)
    private_write(root / 'deploy/compose.yml', old_compose)
    source.write_bytes(old_source)
    subprocess.run(['docker', 'tag', backup, image], check=True)
    subprocess.run(dc + ['up', '-d', '--no-deps', '--no-build', '--force-recreate', '--wait', 'api', 'agent', 'web'], check=True)
    raise

token = None
def call(path, body=None):
    headers = {'Content-Type': 'application/json', 'X-Company-Id': 'emblingo'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request('http://127.0.0.1:8088' + path,
        data=None if body is None else json.dumps(body).encode(), headers=headers)
    with urllib.request.urlopen(request, timeout=35) as response:
        raw = response.read()
        return json.loads(raw) if raw else None
session = call('/api/auth/login', json.loads((root / 'deploy/state/admin-credentials.json').read_text()))
token = session['accessToken']
try:
    result = call('/api/scheduled-leads/verify', {})
    print('Google Places connected for verification only. Broad discovery configuration was preserved.', flush=True)
    print('Existing daily candidates queued for fresh business, website and phone checks. Job:', result['jobId'], flush=True)
finally:
    call('/api/auth/revoke', session['refreshToken'])
