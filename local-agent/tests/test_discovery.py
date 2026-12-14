from types import SimpleNamespace
from unittest.mock import MagicMock
from uuid import uuid4
import json
import pytest
from agent.discovery import DiscoveryRequest, discover_contact, grounded_search
from agent.key_pool import available_keys
from agent.fetcher import FetchError, Page

def request(**changes):
    return DiscoveryRequest(**dict({'business_id':str(uuid4()),'name':'Example Stay','city':'Alappuzha','phone':'+918148340688'},**changes))

def test_only_grounded_actual_pages_can_produce_official_match():
    calls=[]
    def fetch(url):
        calls.append(url)
        return Page('https://example-stay.example/contact','<h1>Example Stay Alappuzha</h1><a href="tel:+916381591646">Call</a>')
    r=discover_contact(request(),fetch,lambda _: (['https://search.example/citation'],None))
    assert r.state=='Conflict' and r.website=='https://example-stay.example/contact' and r.discovery_status=='WebsiteFound'
    assert r.phones==['+916381591646'] and len(calls)==1

def test_directories_are_not_treated_as_official_sites():
    r=discover_contact(request(),lambda u:Page('https://www.booking.com/hotel/stay','Example Stay Alappuzha <a href="tel:+918148340688">Call</a>'),lambda _: (['https://source.example/ref'],None))
    assert r.state=='Unconfirmed' and not r.website

def test_multiple_matching_domains_stay_ambiguous():
    r=discover_contact(request(),lambda u:Page(u,'Example Stay Alappuzha <a href="tel:+918148340688">Call</a>'),lambda _: (['https://example-stay-one.example/','https://example-stay-two.example/'],None))
    assert r.discovery_status=='Ambiguous' and not r.phones and not r.website

def test_missing_city_does_not_search_personal_names():
    def unexpected(*args):pytest.fail('Ambiguous identity was searched')
    r=discover_contact(request(city=''),unexpected,unexpected)
    assert r.discovery_status=='NeedsIdentity'

def test_quota_is_reported_without_inventing_website_or_closure():
    def search(_):raise FetchError('Quota exhausted')
    r=discover_contact(request(),lambda _:None,search)
    assert r.discovery_status=='ProviderUnavailable' and r.state=='Unconfirmed' and not r.closure_detected
    assert not r.search_completed


def test_completed_search_and_fetch_failures_are_distinguished():
    r=discover_contact(request(),lambda _:None,lambda _: ([],None))
    assert r.search_completed and r.fetch_failures==0 and r.discovery_status=='NoOfficialWebsite'
    def unavailable(_):raise FetchError('Unavailable')
    r=discover_contact(request(),unavailable,lambda _: (['https://example-stay.example/'],None))
    assert r.search_completed and r.fetch_failures==1
    assert not r.website and r.state=='Unconfirmed'


def test_supplied_unrelated_directory_cannot_bypass_official_identity_gate():
    r=discover_contact(request(website='https://unrelated-directory.example/listing'),
        lambda u:Page(u,'Example Stay Alappuzha <a href="tel:+918148340688">Call</a>'),lambda _: ([],None))
    assert r.discovery_status=='NoOfficialWebsite' and not r.identity_matched

def test_configured_key_failover_and_persistent_cooldown(monkeypatch,tmp_path):
    from google import genai
    monkeypatch.setenv('GEMINI_API_KEY','test-primary-key')
    monkeypatch.setenv('GEMINI_FALLBACK_API_KEYS',json.dumps(['test-secondary-key']))
    monkeypatch.setenv('RAG_ENABLED','true')
    monkeypatch.setenv('RAG_USAGE_PATH',str(tmp_path/'usage.sqlite3'))
    used=[]
    class Quota(Exception):code=429
    def client(**kwargs):
        used.append(kwargs['api_key']);mock=MagicMock()
        if kwargs['api_key']=='test-primary-key':mock.__enter__.return_value.models.generate_content.side_effect=Quota()
        else:mock.__enter__.return_value.models.generate_content.return_value=SimpleNamespace(candidates=[SimpleNamespace(grounding_metadata=SimpleNamespace(grounding_chunks=[SimpleNamespace(web=SimpleNamespace(uri='https://official.example/'))],search_entry_point=None))])
        return mock
    monkeypatch.setattr(genai,'Client',client)
    sources,_=grounded_search(request())
    assert sources==['https://official.example/']
    assert used==['test-primary-key','test-secondary-key']
    assert available_keys()==['test-secondary-key']


def test_directory_identity_is_not_official_website():
    for url in ['https://www.guestreservations.com/example-stay/booking','https://momantza.com/hotels/kerala/alappuzha','https://airial.travel/restaurants/example-stay']:
        r=discover_contact(request(),lambda u:Page(url,'Example Stay Alappuzha <a href="tel:+916381591646">Call</a>'),lambda _:([url],None))
        assert r.discovery_status=='NoOfficialWebsite' and not r.phones and not r.website


def test_parent_brand_page_requires_property_copyright_and_title():
    html='<title>Example Stay | Parent Brand</title>Example Stay Alappuzha Reach out to us Reservations: +91 6381591646 &copy; Copyright 2026 Example Stay'
    r=discover_contact(request(),lambda u:Page(u,html),lambda _: (['https://parent.example/property/example-stay'],None))
    assert r.state=='Conflict' and r.website
    bad=html.replace('&copy; Copyright 2026 Example Stay','&copy; Copyright 2026 Generic Booking Directory')
    r=discover_contact(request(),lambda u:Page(u,bad),lambda _: (['https://parent.example/property/example-stay'],None))
    assert r.state=='Unconfirmed' and not r.website


def test_business_name_in_directory_subdomain_does_not_establish_ownership():
    from agent.discovery import business_domain
    assert not business_domain("Noel's Homestay",'https://noels-beach-homestay.kerala-hotels.net/en/')
    assert not business_domain('Example Stay','https://example-stay.unrelated-directory.com/')
