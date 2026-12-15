"""Free, bounded Tavily search. Search snippets never verify contact details."""
import json
import os
import re
from urllib.parse import urlsplit
import sqlite3
import urllib.error
import urllib.request
from datetime import datetime, timezone
from pathlib import Path
from .fetcher import FetchError


def tavily_search(request):
    path = os.getenv('RAG_USAGE_PATH', '/data/rag-usage.sqlite3')
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    with sqlite3.connect(path, timeout=2) as db:
        db.execute('CREATE TABLE IF NOT EXISTS contact_search_usage (day TEXT PRIMARY KEY, requests INTEGER NOT NULL)')
        db.execute('BEGIN IMMEDIATE')
        day = datetime.now(timezone.utc).date().isoformat()
        row = db.execute('SELECT requests FROM contact_search_usage WHERE day=?', (day,)).fetchone()
        limit = max(1, min(200, int(os.getenv('CONTACT_SEARCH_DAILY_LIMIT', '100'))))
        if row and row[0] >= limit:
            raise FetchError('Automatic contact search daily budget reached.')
        db.execute('INSERT INTO contact_search_usage VALUES (?,1) ON CONFLICT(day) DO UPDATE SET requests=requests+1', (day,))
    from .contacts import CITY_ALIASES, brand_words, normalized
    clean_name=re.sub(r'["\\]', '', request.name)
    aliases=CITY_ALIASES.get(request.city.lower().strip(),(request.city,))
    region={'pozhuthana':'Wayanad Kalpetta'}.get(request.city.lower().strip(), ' '.join(aliases))
    brand=' '.join(brand_words(clean_name))
    compact=''.join(brand_words(clean_name))
    queries=[f'"{clean_name}" {region} Kerala India contact website',
             f'"{compact if len(compact)>=5 else clean_name}" {region} {request.category} Kerala website']
    headers = {'Content-Type': 'application/json', 'User-Agent': 'LocalLeadAi-Agent/1.0'}
    key = os.getenv('TAVILY_API_KEY', '').strip()
    if key:
        headers['Authorization'] = 'Bearer ' + key
    else:
        headers['X-Tavily-Access-Mode'] = 'keyless'
    try:
        # Ignore ambient proxies; credentials go only to the fixed provider endpoint.
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
        from .discovery import candidate_url, business_domain, DIRECTORIES
        urls=[]
        for query in queries:
            from .public_sources import reserve_credit
            reserve_credit()
            payload={'query':query,'search_depth':'basic','max_results':10,'country':'india',
                     'exact_match':True,'include_answer':False,'include_raw_content':False,
                     'exclude_domains':list(DIRECTORIES)[:50]}
            req=urllib.request.Request('https://api.tavily.com/search',data=json.dumps(payload).encode(),headers=headers)
            with opener.open(req,timeout=8) as response:
                raw=response.read(512001)
            if len(raw)>512000:raise FetchError('Tavily search response exceeded the size limit.')
            data=json.loads(raw)
            if not isinstance(data,dict) or not isinstance(data.get('results'),list):raise FetchError('Tavily search returned an invalid response.')
            for item in data['results'][:20]:
                if not isinstance(item,dict):continue
                candidates=[item.get('url','')]
                # Explicit website references can discover an official domain from
                # another page. Snippet phones are never extracted as evidence.
                candidates+=re.findall(r'(?:https?://|www\.)[A-Za-z0-9][A-Za-z0-9._~:/?#@!$&()*+,;=%-]*',str(item.get('content',''))[:6000])[:4]
                for url in candidates:
                    url=url.rstrip('.,;)')
                    if url.startswith('www.'):url='https://'+url
                    if candidate_url(url) and url not in urls:urls.append(url)
            if query==queries[1] and len(queries)==2:
                parent=next((urlsplit(u).hostname for u in urls if '/destination/' in u and not business_domain(request.name,u)),None)
                if parent:queries.append(f'site:{parent} "{compact}" contact')
        def rank(url):
            if business_domain(request.name,url):return 0
            if len(compact)>=5 and compact in normalized(url):return 1
            return 2
        urls.sort(key=rank)
        return urls[:6],None
    except urllib.error.HTTPError as error:
        if error.code in (401, 403, 429, 432, 433):
            raise FetchError('Tavily free search access is limited or unavailable. Retry later or configure a free Tavily API key; contacts remain unconfirmed.') from None
        raise FetchError('Tavily search is temporarily unavailable; contacts remain unconfirmed.') from None
    except (OSError, ValueError):
        raise FetchError('Tavily search could not complete; contacts remain unconfirmed.') from None


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def web_search(request):
    provider = os.getenv('CONTACT_SEARCH_PROVIDER', 'tavily').lower()
    if provider == 'tavily':
        return tavily_search(request)
    if provider == 'gemini':
        from .discovery import grounded_search
        return grounded_search(request)
    raise FetchError('Contact search provider is not configured correctly.')
