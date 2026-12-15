"""Free-tier searches; only fetched, structured listing facts are evidence."""
import json
import os
import re
import sqlite3
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import urlsplit
import urllib.request
from .contacts import ContactPage, name_matches, city_matches, phone_number, normalized, labelled_phones
from .fetcher import FetchError, UnsafeUrl
from .models import Contract
from pydantic import Field

_account_retry_after = 0.0


def reserve_credit():
    import time
    global _account_retry_after
    key = os.getenv('TAVILY_API_KEY', '').strip()
    path = os.getenv('RAG_USAGE_PATH', '/data/rag-usage.sqlite3')
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    with sqlite3.connect(path, timeout=15) as db:
        db.execute('CREATE TABLE IF NOT EXISTS free_search_month (month TEXT PRIMARY KEY, credits INTEGER NOT NULL)')
        db.execute('CREATE TABLE IF NOT EXISTS free_account_allowance (month TEXT PRIMARY KEY, checked REAL, ceiling INTEGER)')
        db.execute('BEGIN IMMEDIATE')
        month = datetime.now(timezone.utc).strftime('%Y-%m')
        row = db.execute('SELECT credits FROM free_search_month WHERE month=?', (month,)).fetchone()
        used = row[0] if row else 0
        ceiling = 900
        if key:
            cached = db.execute('SELECT checked,ceiling FROM free_account_allowance WHERE month=?', (month,)).fetchone()
            if cached and time.time()-cached[0] < 600:
                ceiling = min(ceiling,cached[1])
            else:
                if time.time() < _account_retry_after:
                    raise FetchError('Free account check is cooling down after provider rate limiting.')
                from .web_search import NoRedirect
                try:
                    request = urllib.request.Request('https://api.tavily.com/usage', headers={'Authorization':'Bearer '+key})
                    with urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect()).open(request, timeout=8) as response:
                        account = json.loads(response.read(64000))['account']
                    if account.get('current_plan') != 'Researcher' or account.get('paygo_usage',0) != 0 or account.get('paygo_limit') not in (None,0):
                        raise FetchError('Free-only account unavailable; no paid search allowed.')
                    ceiling = min(900,used+max(0,min(900,account['plan_limit'])-account['plan_usage']-5))
                    db.execute('INSERT INTO free_account_allowance VALUES (?,?,?) ON CONFLICT(month) DO UPDATE SET checked=excluded.checked,ceiling=excluded.ceiling', (month,time.time(),ceiling))
                except (OSError,ValueError,KeyError,TypeError):
                    _account_retry_after = time.time()+65
                    raise FetchError('Cannot confirm free account allowance; search paused.') from None
        if used >= ceiling:
            raise FetchError('Free monthly search allowance reached; no paid fallback.')
        db.execute('INSERT INTO free_search_month VALUES (?,1) ON CONFLICT(month) DO UPDATE SET credits=credits+1', (month,))


def search(query):
    from .web_search import NoRedirect
    key = os.getenv('TAVILY_API_KEY', '').strip()
    if not key:
        raise FetchError('Free Tavily key is not configured.')
    reserve_credit()
    req = urllib.request.Request('https://api.tavily.com/search', data=json.dumps({'query':query,
        'search_depth':'basic','max_results':8,'include_answer':False,'include_raw_content':False}).encode(),
        headers={'Content-Type':'application/json','Authorization':'Bearer '+key})
    try:
        with urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect()).open(req, timeout=10) as response:
            data = json.loads(response.read(512001))
        return [r['url'] for r in data.get('results',[]) if isinstance(r,dict) and isinstance(r.get('url'),str)][:8]
    except (OSError, ValueError):
        raise FetchError('Free search unavailable; no evidence inferred.') from None


def objects(value):
    if isinstance(value, dict):
        yield value
        for v in value.values():
            yield from objects(v)
    elif isinstance(value,list):
        for v in value:
            yield from objects(v)


def listings(urls, fetcher, identity=None):
    from .discovery import candidate_url
    for url in urls[:8]:
        try:
            page = fetcher(url)
            parser = ContactPage(); parser.feed(page.html)
            if re.search(r'permanently\s+closed|no longer\s+(?:operating|in business)', ' '.join(parser.text), re.I):
                continue
            if identity is not None:
                import html
                text=' '.join(parser.text)
                title=re.search(r'<title[^>]*>(.*?)</title>',page.html,re.I|re.S)
                heading=re.search(r'<h1[^>]*>(.*?)</h1>',page.html,re.I|re.S)
                headings=' '.join(html.unescape(re.sub('<[^>]+>',' ',m.group(1))) for m in (title,heading) if m)
                exact_name=normalized(identity.name)
                wanted=phone_number(identity.phone or '')
                aggregate=bool(re.search(r'/search(?:[/?]|$)|/category/|/nct-|/top-',page.url,re.I))
                if not aggregate and len(exact_name)>=5 and exact_name in normalized(headings) and city_matches(identity.city,headings+' '+text) and wanted and wanted in (parser.phones|labelled_phones(text)):
                    from .discovery import business_domain
                    yield {'name':identity.name,'phone':wanted,'address':identity.city,'city':identity.city,'category':identity.category,
                        'website':page.url if candidate_url(page.url) and business_domain(identity.name,page.url) else None,'source':page.url}
            for obj in objects(parser.structured):
                name, phone, address = obj.get('name'), phone_number(str(obj.get('telephone',''))), obj.get('address')
                if not isinstance(name,str) or not phone or not isinstance(address,dict):
                    continue
                types = obj.get('@type',[])
                types = [types] if isinstance(types,str) else types
                if not isinstance(types,list) or not any(str(t).endswith(('LocalBusiness','GeneralContractor','HomeAndConstructionBusiness','ProfessionalService','InteriorDesignService','Organization','MedicalClinic','MedicalBusiness','Dentist','Physician','Hospital','Store','HVACBusiness','Plumber','Electrician','MovingCompany','AutoRepair','AutoWash','LodgingBusiness','Hotel','BedAndBreakfast','Caterer','EducationalOrganization')) for t in types):
                    continue
                text = ' '.join(str(v) for v in address.values() if isinstance(v,(str,int)))
                yield {'name':name[:180], 'phone':phone,'address':text[:400], 'city':str(address.get('addressLocality',''))[:120],
                    'category':str(obj.get('description',''))[:500]+' '+' '.join(str(t) for t in types),
                    'website':obj.get('url') if isinstance(obj.get('url'),str) and candidate_url(obj['url']) else None,'source':page.url}
        except (FetchError,UnsafeUrl,ValueError,TypeError):
            continue


class PublicSearch(Contract):
    city: str = Field(min_length=2,max_length=120)
    category: str = Field(min_length=2,max_length=120)


CATEGORY_RULES = [
    (r'interior|modular kitchen','interior designer'),
    (r'building|builder|construction|renovation|architect|waterproof|roofing|fabricat|upvc|aluminium|glass work|pool contractor','construction contractor'),
    (r'solar|security system|cctv|fire safety|water treatment|landscap|garden|plumb|electric|hvac|air.condition|refrigerat|pest|cleaning','home services'),
    (r'furniture|manufacturer|manufacturing|commercial kitchen|printing|signage','manufacturer'),
    (r'wholesale|distributor','wholesale'),
    (r'photograph|wedding|cater|event planner|event management|event rental|lighting rental','wedding services'),
    (r'homestay|guest.house|resort|hotel|lodging|bed.and.breakfast','homestay'),
    (r'tuition|coaching|ielts|language|vocational|training|dance|music|art academy|sports coaching','coaching'),
    (r'car.detail|auto.repair|car.wash|garage|laundry|moving|movers|equipment rental|tool rental|tailor|boutique|cake|pet.board|pet.groom|surveying','specialist services')]


def discover(request, fetcher):
    rows=[]
    health = bool(re.search(r'clinic|health|dentist|dental|hospital|medical',request.category,re.I))
    for row in listings(search(f'{request.category} {request.city} Kerala business contact address'),fetcher):
        rule=next(((pattern,category) for pattern,category in CATEGORY_RULES if re.search(pattern,request.category,re.I)),None)
        pattern = r'clinic|healthcare|dentist|dental|physician|hospital|medical' if health else rule[0] if rule else r'(?!)'
        if not city_matches(request.city,row['address']) or not re.search(pattern,row['category'],re.I):
            continue
        if health:
            row['category'] = 'dentist' if re.search(r'dental|dentist',row['category'],re.I) else 'hospital' if re.search(r'hospital',row['category'],re.I) else 'clinic'
        else:
            row['category'] = rule[1]
        if not any(r['phone']==row['phone'] for r in rows): rows.append(row)
    return rows[:8]


def verify(request, fetcher):
    rows=[]
    for row in listings(search(f'"{request.name}" {request.city} Kerala contact phone'),fetcher,request):
        if (urlsplit(row['source']).hostname or '').removeprefix('www.') in ('mapcarta.com','openstreetmap.org','yappe.in','maps.me'):
            continue
        if not name_matches(request.name,row['name']) or not city_matches(request.city,row['address']):continue
        if row['phone'] != phone_number(request.phone or ''):continue
        rows.append(row)
    def owner_domain(url):
        labels=(urlsplit(url).hostname or '').lower().split('.')
        count=3 if '.'.join(labels[-2:]) in ('co.in','org.in','com.au','co.uk') else 2
        return '.'.join(labels[-count:])
    hosts={owner_domain(r['source']) for r in rows}
    if len(hosts)<2:
        return {'state':'Unconfirmed','message':'Two distinct fetched public sources did not corroborate name, locality and saved phone.'}
    websites={r['website'] for r in rows if r['website']}
    return {'state':'Corroborated','message':'Name, locality and phone corroborated on two distinct fetched public listing domains. Operating status and buying interest remain unconfirmed.',
        'phone':rows[0]['phone'],'website':next(iter(websites),None),'sourceUrl':rows[0]['source']}
