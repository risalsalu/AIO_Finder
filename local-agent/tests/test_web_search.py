import json
from unittest.mock import MagicMock
import pytest
from agent.web_search import tavily_search, web_search
from agent.discovery import DiscoveryRequest
from agent.fetcher import FetchError

@pytest.fixture
def setup(monkeypatch,tmp_path):
 monkeypatch.setenv('RAG_USAGE_PATH',str(tmp_path/'usage.db'))
 monkeypatch.delenv('TAVILY_API_KEY',raising=False)
 return DiscoveryRequest(business_id='example',name='Example Stay',city='Alappuzha',phone='PRIVATE-PHONE')

def test_keyless_search_filters_directories_and_does_not_send_phone(monkeypatch,setup):
 import urllib.request
 opener=MagicMock();response=opener.open.return_value.__enter__.return_value
 response.read.return_value=json.dumps({'results':[{'url':'https://booking.com/stay'},{'url':'http://user:password@example.com/'},{'url':'https://example-stay.example/'},{'url':'https://example-stay.example/'}]}).encode()
 monkeypatch.setattr(urllib.request,'build_opener',lambda *a:opener)
 assert tavily_search(setup)==(['https://example-stay.example/'],None)
 req=opener.open.call_args.args[0]
 assert req.get_header('X-tavily-access-mode')=='keyless'
 assert 'PRIVATE-PHONE' not in req.data.decode()
 assert not req.get_header('Authorization')

def test_rate_limit_is_unconfirmed_and_not_retried(monkeypatch,setup):
 import urllib.request,urllib.error
 opener=MagicMock();opener.open.side_effect=urllib.error.HTTPError('https://api.tavily.com/search',429,'limit',{},None)
 monkeypatch.setattr(urllib.request,'build_opener',lambda *a:opener)
 with pytest.raises(FetchError,match='free search access'):tavily_search(setup)
 assert opener.open.call_count==1

def test_daily_budget_stops_request(monkeypatch,setup):
 import urllib.request
 monkeypatch.setenv('CONTACT_SEARCH_DAILY_LIMIT','1')
 opener=MagicMock();opener.open.return_value.__enter__.return_value.read.return_value=b'{"results":[]}'
 monkeypatch.setattr(urllib.request,'build_opener',lambda *a:opener)
 tavily_search(setup)
 with pytest.raises(FetchError,match='daily budget'):tavily_search(setup)
 assert opener.open.call_count==2

def test_unknown_provider_does_not_fall_back_silently(monkeypatch,setup):
 monkeypatch.setenv('CONTACT_SEARCH_PROVIDER','invalid')
 with pytest.raises(FetchError,match='provider'):web_search(setup)
