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
