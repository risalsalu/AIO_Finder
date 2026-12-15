import json
from unittest.mock import patch
from types import SimpleNamespace
from agent.public_sources import verify, discover
from agent.fetcher import Page

def page(url, phone='+919876543210', name='Acme Interiors', city='Kochi'):
    obj={'@type':'GeneralContractor','name':name,'telephone':phone,'description':'Interior contractor','address':{'addressLocality':city,'addressRegion':'Kerala'}}
    return Page(url,'<script type="application/ld+json">'+json.dumps(obj)+'</script>')

def test_two_fetched_domains_required():
    request=SimpleNamespace(name='Acme Interiors',city='Kochi',phone='9876543210')
    with patch('agent.public_sources.search',return_value=['https://one.example/a','https://two.example/a']):
        assert verify(request,page)['state']=='Corroborated'
    with patch('agent.public_sources.search',return_value=['https://one.example/a','https://one.example/b']):
        assert verify(request,page)['state']=='Unconfirmed'
    with patch('agent.public_sources.search',return_value=['https://a.one.example/a','https://b.one.example/b']):
        assert verify(request,page)['state']=='Unconfirmed'

def test_wrong_phone_city_or_name_never_verifies():
    request=SimpleNamespace(name='Acme Interiors',city='Kochi',phone='9876543210')
    for changes in [{'phone':'+919000000000'},{'name':'Other Contractors'},{'city':'Kannur'}]:
        with patch('agent.public_sources.search',return_value=['https://one.example/a','https://two.example/a']):
            assert verify(request,lambda u:page(u,**changes))['state']=='Unconfirmed'

def test_snippet_without_fetched_structured_facts_is_not_a_lead():
    with patch('agent.public_sources.search',return_value=['https://one.example/a']):
        assert discover(SimpleNamespace(city='Kochi',category='interior designer'),lambda u:Page(u,'Acme Interiors Kochi phone 9876543210'))==[]

def test_free_account_check_is_cached_but_each_search_reserves_credit():
    import tempfile, os, sqlite3
    from unittest.mock import MagicMock
    from agent.public_sources import reserve_credit
    with tempfile.TemporaryDirectory() as directory:
        path=directory+'/usage.db'
        opener=MagicMock()
        opener.open.return_value.__enter__.return_value.read.return_value=json.dumps({'account':{'current_plan':'Researcher','plan_usage':100,'plan_limit':1000,'paygo_usage':0,'paygo_limit':None}}).encode()
        with patch.dict(os.environ,{'RAG_USAGE_PATH':path,'TAVILY_API_KEY':'test-only'}), patch('urllib.request.build_opener',return_value=opener):
            for _ in range(3):reserve_credit()
        assert opener.open.call_count==1
        with sqlite3.connect(path) as db:
            assert db.execute('SELECT credits FROM free_search_month').fetchone()[0]==3

def test_clinics_are_discovered_from_their_own_structured_category():
    with patch('agent.public_sources.search',return_value=['https://clinic.example/a']):
        obj={'@type':'MedicalClinic','name':'Sample Clinic','telephone':'+919876543210','address':{'addressLocality':'Kochi'}}
        fetch=lambda u:Page(u,'<script type="application/ld+json">'+json.dumps(obj)+'</script>')
        rows=discover(SimpleNamespace(city='Kochi',category='clinic'),fetch)
        assert len(rows)==1 and rows[0]['category']=='clinic'
        assert discover(SimpleNamespace(city='Kochi',category='builder'),fetch)==[]

def test_named_detail_pages_can_corroborate_labelled_contact_without_schema():
    request=SimpleNamespace(name='Example Printing',city='Kochi',phone='9876543210',category='printing')
    html='<title>Example Printing Kochi</title><h1>Example Printing</h1><p>Kochi</p><p>Phone: +91 9876543210</p>'
    with patch('agent.public_sources.search',return_value=['https://one.example/detail','https://two.example/detail']):
        assert verify(request,lambda u:Page(u,html))['state']=='Corroborated'
        assert verify(request,lambda u:Page(u,html.replace('Example Printing','Other Printing')))['state']=='Unconfirmed'
        assert verify(request,lambda u:Page(u,html.replace('9876543210','9000000000')))['state']=='Unconfirmed'
    with patch('agent.public_sources.search',return_value=['https://one.example/search/all','https://two.example/category/printers']):
        assert verify(request,lambda u:Page(u,html))['state']=='Unconfirmed'
