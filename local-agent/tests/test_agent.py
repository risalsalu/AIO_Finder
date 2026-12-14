import socket
from email.message import Message
from uuid import uuid4

import pytest
from fastapi.testclient import TestClient

from agent.app import create_app
from agent.fetcher import FetchError, Page, UnsafeUrl, fetch_page, normalize_url, public_addresses

KEY = "test-service-credential-" + "a" * 32
HEADERS = {"Authorization": "Bearer " + KEY}
HTML = '''<html><head><title>Provider Site</title><meta name="description" content="A real business">
<meta name="viewport" content="width=device-width,initial-scale=1"><link rel="icon" href="/logo.ico"></head>
<body><a href="mailto:hello@example.com">Email</a><a href="https://facebook.com/example">Social</a>
<a href="https://api.whatsapp.com/send?phone=919876543210">WhatsApp</a><form action="/contact"></form>
<script src="/wp-content/theme.js"></script></body></html>'''


def client(fetcher=lambda _: Page("https://example.com/", HTML)):
    return TestClient(create_app(KEY, fetcher), base_url="http://127.0.0.1")


def payload(**kwargs):
    return {"businessId": str(uuid4()), **kwargs}


def test_service_requires_a_secret(monkeypatch):
    monkeypatch.delenv("LOCAL_AGENT_API_KEY", raising=False)
    with pytest.raises(RuntimeError):
        create_app()


def test_health_and_capabilities():
    c = client()
    assert c.get("/health").json()["service"] == "local-lead-agent"
    assert c.get("/v1/capabilities", headers=HEADERS).json()["tools"] == ["website_audit", "official_contact_check", "automatic_contact_discovery"]
    assert c.get("/openapi.json").status_code == 404


@pytest.mark.parametrize("headers", [{}, {"Authorization": "Bearer wrong"}])
def test_bad_credentials_do_not_run_tools(headers):
    def unexpected(_):
        pytest.fail("Unauthenticated request executed a tool")
    assert client(unexpected).post("/v1/audits/website", json=payload(website="https://example.com"), headers=headers).status_code == 401


def test_html_audit_round_trips_contract_without_simulated_metrics():
    data = payload(website="https://example.com", rating=4.5)
    response = client().post("/v1/audits/website", json=data, headers=HEADERS)
    assert response.status_code == 200, response.text
    result = response.json()
    assert result["businessId"] == data["businessId"]
    assert result["analysis"]["seoTitle"] == "Provider Site"
    assert result["analysis"]["detectedEmail"] == "hello@example.com"
    assert result["analysis"]["whatsAppNumber"] == "919876543210"
    assert result["analysis"]["contactFormUrl"] == "https://example.com/contact"
    assert result["analysis"]["detectedTechStack"] == "WordPress"
    assert result["analysis"]["hasSsl"] is True
    assert result["analysis"]["pageSpeedScore"] is None
    assert result["analysis"]["websiteQualityScore"] == 100
    assert result["leadScore"]["finalScore"] == 0


def test_missing_website_is_a_valid_audit_without_network_access():
    def unexpected(_):
        pytest.fail("Missing website caused a network request")
    result = client(unexpected).post("/v1/audits/website", json=payload(), headers=HEADERS).json()
    assert result["analysis"]["websiteQualityScore"] == 0
    assert result["leadScore"]["finalScore"] == 90


def test_custom_weights_and_scores_are_bounded():
    data = payload(weights={"noWebsite": 100, "noHttps": 100})
    result = client().post("/v1/audits/website", json=data, headers=HEADERS).json()
    assert result["leadScore"]["finalScore"] == 100


def test_invalid_payloads_and_browser_requests_are_rejected():
    c = client()
    assert c.post("/v1/audits/website", json=payload(rating=6), headers=HEADERS).status_code == 422
    assert c.post("/v1/audits/website", json=payload(command="shell"), headers=HEADERS).status_code == 422
    assert c.post("/v1/audits/website", json=payload(), headers={**HEADERS, "Origin": "https://evil.example"}).status_code == 403
    assert c.get("/health", headers={"Host": "evil.example"}).status_code == 400
    assert c.post("/v1/audits/website", content="x" * 16385, headers=HEADERS).status_code == 413


@pytest.mark.parametrize("url", ["file:///secret", "ftp://example.com", "https://user:pass@example.com", "http://example.com:22", "http://example.com/\nheader"])
def test_unsafe_url_formats(url):
    with pytest.raises(UnsafeUrl):
        normalize_url(url)


@pytest.mark.parametrize("address", ["127.0.0.1", "10.0.0.1", "169.254.169.254", "192.168.1.1", "::1", "::ffff:127.0.0.1"])
def test_private_dns_addresses_are_blocked(monkeypatch, address):
    monkeypatch.setattr(socket, "getaddrinfo", lambda *a, **k: [(socket.AF_INET, socket.SOCK_STREAM, 6, "", (address, 80))])
    with pytest.raises(UnsafeUrl):
        public_addresses("example.com", 80)


def test_private_redirect_is_rejected_before_second_connection(monkeypatch):
    addresses = iter([["93.184.216.34"], ["127.0.0.1"]])
    monkeypatch.setattr(socket, "getaddrinfo", lambda *a, **k: [(socket.AF_INET, socket.SOCK_STREAM, 6, "", (next(addresses)[0], 80))])
    connections = []
    class FakeSocket:
        def close(self): pass
    monkeypatch.setattr(socket, "create_connection", lambda *a, **k: FakeSocket())
    class Redirect:
        status = 302
        def getheader(self, name): return "http://127.0.0.1/secret"
    class Connection:
        def __init__(self, *a, **k): connections.append(a)
        def request(self, *a, **k): pass
        def getresponse(self): return Redirect()
        def close(self): pass
    monkeypatch.setattr("http.client.HTTPConnection", Connection)
    with pytest.raises(UnsafeUrl):
        fetch_page("http://example.com")
    assert len(connections) == 1


def test_fetch_failure_is_not_scored_as_a_bad_website():
    def failed(_):
        raise FetchError("Website fetch timed out.")
    response = client(failed).post("/v1/audits/website", json=payload(website="https://example.com"), headers=HEADERS)
    assert response.status_code == 502
    assert "analysis" not in response.json()


def test_social_hostname_spoofing_does_not_count_as_social_presence():
    response = client(lambda _: Page("https://example.com", '<a href="https://facebook.com.evil.example/">Fake</a>')).post(
        "/v1/audits/website", json=payload(website="https://example.com"), headers=HEADERS)
    assert response.json()["analysis"]["socialLinks"] is None


def test_malformed_links_do_not_break_an_audit():
    response = client(lambda _: Page("https://example.com", '<title>Valid</title><a href="http://[">Broken</a>')).post(
        "/v1/audits/website", json=payload(website="https://example.com"), headers=HEADERS)
    assert response.status_code == 200
    assert response.json()["analysis"]["seoTitle"] == "Valid"


def test_fetch_pins_public_ip_and_does_not_forward_service_credentials(monkeypatch):
    monkeypatch.setattr(socket, "getaddrinfo", lambda *a, **k: [(socket.AF_INET, socket.SOCK_STREAM, 6, "", ("93.184.216.34", 80))])
    class FakeSocket:
        def settimeout(self, seconds): assert 0 < seconds <= 15
        def close(self): pass
    def connect(address, timeout):
        assert address == ("93.184.216.34", 80)
        return FakeSocket()
    monkeypatch.setattr(socket, "create_connection", connect)
    class Response:
        status = 200
        headers = Message()
        headers["Content-Type"] = "text/html; charset=utf-8"
        chunks = iter([b"<title>Fetched</title>", b""])
        def getheader(self, name, default=None): return default
        def read1(self, size): return next(self.chunks)
    class Connection:
        def __init__(self, host, port, **kwargs): assert host == "example.com"
        def request(self, method, path, headers):
            assert path == "/contact?test=1"
            assert not any(key.lower() == "authorization" for key in headers)
        def getresponse(self): return Response()
        def close(self): pass
    monkeypatch.setattr("http.client.HTTPConnection", Connection)
    assert fetch_page("http://example.com/contact?test=1").html == "<title>Fetched</title>"


def test_pagespeed_score_is_populated_when_fetcher_returns_value():
    c = TestClient(create_app(KEY, lambda _: Page("https://example.com/", HTML), lambda _: 84.5), base_url="http://127.0.0.1")
    response = c.post("/v1/audits/website", json=payload(website="https://example.com"), headers=HEADERS)
    assert response.status_code == 200
    assert response.json()["analysis"]["pageSpeedScore"] == 84.5
