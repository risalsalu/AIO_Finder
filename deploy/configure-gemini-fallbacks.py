"""Read keys only from stdin, retain protected config, restart agent, queue fresh checks."""
import json,os,re,subprocess,sys,time,urllib.request
from pathlib import Path
root=Path('/opt/aio-finder/deploy');os.chdir(root)
try:
    payload=json.load(sys.stdin)
except (ValueError, UnicodeError):
    raise SystemExit('Could not read the key list. No configuration was changed.')
values=payload.get('apiKeys') if isinstance(payload,dict) else None
if not isinstance(values,list) or not 1<=len(values)<=7:
    raise SystemExit('Supply a JSON list of 1-7 keys. No configuration was changed.')
keys=[]
for index,value in enumerate(values,1):
    if not isinstance(value,str) or not re.fullmatch(r'[A-Za-z0-9_.-]{20,200}',value):
        raise SystemExit(f'Entry #{index} has invalid key formatting. Key contents were not displayed; configuration was not changed.')
    if value not in keys:keys.append(value)
env=root/'.env'
text=env.read_text()
backup=root/'state'/f'gemini-fallbacks-before-{time.time_ns()}.env'
fd=os.open(backup,os.O_CREAT|os.O_EXCL|os.O_WRONLY,0o600)
with os.fdopen(fd,'w') as f:f.write(text)
lines=[line for line in text.splitlines() if not line.startswith('GEMINI_FALLBACK_API_KEYS=')]
lines.append("GEMINI_FALLBACK_API_KEYS='"+json.dumps(keys,separators=(',',':'))+"'")
temp=root/'.env.fallbacks.tmp'
fd=os.open(temp,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
with os.fdopen(fd,'w') as f:f.write('\n'.join(lines)+'\n')
os.replace(temp,env)
dc=['docker','compose','--env-file','.env','-f','compose.yml']
subprocess.run(dc+['config','--quiet'],check=True)
subprocess.run(dc+['up','-d','--no-build','--wait','--force-recreate','agent'],check=True,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
token=None
def req(path,body=None,company=None):
    headers={'Content-Type':'application/json'}
    if token:headers['Authorization']='Bearer '+token
    if company:headers['X-Company-Id']=company
    request=urllib.request.Request('http://127.0.0.1:8088'+path,data=None if body is None else json.dumps(body).encode(),headers=headers)
    with urllib.request.urlopen(request,timeout=35) as r:
        content=r.read();return json.loads(content) if content else None
auth=req('/api/auth/login',json.loads((root/'state/admin-credentials.json').read_text()));token=auth['accessToken']
try:
    for company in ['neoriz','emblingo']:
        run=req('/api/contact-batches',{},company)['run']
        print(f"Configured fallback keys; {company} batch queued for {len(run['items'])} accessible leads. No messages sent.")
finally:req('/api/auth/revoke',auth['refreshToken'])
