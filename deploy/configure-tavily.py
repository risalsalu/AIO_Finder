"""Read keys only from stdin, retain protected config, restart agent, queue fresh checks."""
import json,os,re,subprocess,sys,time,urllib.request
from pathlib import Path
root=Path('/opt/aio-finder/deploy');os.chdir(root)
try:
    payload=json.load(sys.stdin)
except (ValueError, UnicodeError):
    raise SystemExit('Could not read the key list. No configuration was changed.')
key=payload.get('apiKey') if isinstance(payload,dict) else None
if not isinstance(key,str) or not re.fullmatch(r'tvly-[A-Za-z0-9_-]{10,200}',key):
    raise SystemExit('Supply a valid copied Tavily API key. No configuration was changed.')
if '--validate-only' in sys.argv:
    print('Tavily key format validated. No configuration was changed.')
    raise SystemExit(0)
# Confirm the account can search before saving or restarting anything.
probe=urllib.request.Request('https://api.tavily.com/search', data=json.dumps({'query':'Grassroots Wayanad official website','search_depth':'basic','max_results':1}).encode(),headers={'Content-Type':'application/json','Authorization':'Bearer '+key})
try:
    with urllib.request.urlopen(probe,timeout=15) as response:
        result=json.load(response)
    if not isinstance(result.get('results'),list):raise ValueError()
except Exception:
    raise SystemExit('Tavily key could not perform a search. Check its account credits; no configuration was changed.') from None

env=root/'.env'
text=env.read_text()
backup=root/'state'/f'tavily-before-{time.time_ns()}.env'
fd=os.open(backup,os.O_CREAT|os.O_EXCL|os.O_WRONLY,0o600)
with os.fdopen(fd,'w') as f:f.write(text)
lines=[line for line in text.splitlines() if not line.startswith(('TAVILY_API_KEY=','CONTACT_SEARCH_PROVIDER='))]
lines.extend(['TAVILY_API_KEY='+key,'CONTACT_SEARCH_PROVIDER=tavily'])
temp=root/'.env.tavily.tmp'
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
        print(f"Configured free-account Tavily search; {company} batch queued for {len(run['items'])} accessible leads. No messages sent.")
finally:req('/api/auth/revoke',auth['refreshToken'])
