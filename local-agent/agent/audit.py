import json
import os
import re
from datetime import datetime, timezone
from html.parser import HTMLParser
from urllib.parse import parse_qs, urlencode, urljoin, urlsplit
from urllib.request import Request, urlopen

from .fetcher import Page
from .models import Analysis, AuditRequest, AuditResult, Score

SOCIAL_HOSTS = {"facebook.com", "instagram.com", "twitter.com", "x.com", "linkedin.com", "youtube.com"}


def web_url(base: str, value: str) -> str | None:
    try:
        resolved = urljoin(base, value)
        parts = urlsplit(resolved)
        return resolved if parts.scheme in ("http", "https") and parts.hostname and not parts.username and not parts.password else None
    except ValueError:
        return None


class WebsiteParser(HTMLParser):
    def __init__(self, url: str):
        super().__init__(convert_charrefs=True)
        self.url = url
        self.in_title = False
        self.title_parts: list[str] = []
        self.description = None
        self.responsive = False
        self.favicon = None
        self.email = None
        self.whatsapp = None
        self.contact = None
        self.socials: set[str] = set()

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == "title":
            self.in_title = True
        if tag == "meta":
            name = (attrs.get("name") or "").lower()
            content = attrs.get("content") or ""
            if name == "viewport" and "width=device-width" in content.replace(" ", "").lower():
                self.responsive = True
            if name == "description":
                self.description = content.strip() or None
        if tag == "link" and "icon" in (attrs.get("rel") or "").lower().split():
            self.favicon = web_url(self.url, attrs.get("href") or "")
        if tag == "form" and attrs.get("action"):
            self.contact = web_url(self.url, attrs["action"])
        if tag != "a":
            return
        href = (attrs.get("href") or "").strip()
        if href.lower().startswith("mailto:"):
            candidate = href[7:].split("?")[0]
            if re.fullmatch(r"[^\s@]+@[^\s@]+\.[^\s@]+", candidate):
                self.email = candidate[:150]
        resolved = web_url(self.url, href)
        if not resolved:
            return
        parts = urlsplit(resolved)
        host = (parts.hostname or "").lower().removeprefix("www.")
        if any(host == social or host.endswith("." + social) for social in SOCIAL_HOSTS):
            self.socials.add(resolved)
        if host == "wa.me":
            candidate = parts.path.strip("/")
            if re.fullmatch(r"\+?\d{6,15}", candidate):
                self.whatsapp = candidate
        if host == "api.whatsapp.com":
            candidate = parse_qs(parts.query).get("phone", [""])[0]
            if re.fullmatch(r"\+?\d{6,15}", candidate):
                self.whatsapp = candidate
        if self.contact is None and "contact" in parts.path.lower():
            self.contact = resolved[:500]

    def handle_endtag(self, tag):
        if tag == "title":
            self.in_title = False

    def handle_data(self, data):
        if self.in_title:
            self.title_parts.append(data)


def fetch_pagespeed_score(url: str, timeout: float = 8.0) -> float | None:
    """Optionally fetches mobile Lighthouse performance score (0-100) from Google PageSpeed Insights."""
    if os.environ.get("PAGESPEED_ENABLED", "").strip().lower() != "true":
        return None
    try:
        params = {"url": url, "strategy": "mobile", "category": "performance"}
        api_key = os.environ.get("PAGESPEED_API_KEY", "").strip()
        if api_key:
            params["key"] = api_key
        endpoint = f"https://www.googleapis.com/pagespeedonline/v5/runPagespeed?{urlencode(params)}"
        req = Request(endpoint, headers={"User-Agent": "LocalLeadAi-Agent/1.0"})
        with urlopen(req, timeout=timeout) as resp:
            data = json.loads(resp.read().decode("utf-8"))
        score = data.get("lighthouseResult", {}).get("categories", {}).get("performance", {}).get("score")
        if isinstance(score, (int, float)):
            return round(max(0.0, min(100.0, float(score) * 100.0)), 1)
    except Exception:
        return None
    return None


def audit_website(request: AuditRequest, page: Page | None, page_speed_score: float | None = None) -> AuditResult:
    now = datetime.now(timezone.utc)
    weights = request.weights
    if page is None:
        details = {"No Website": weights.no_website, "No HTTPS (Website missing)": weights.no_https,
                   "No Mobile Responsiveness (Website missing)": weights.no_responsive,
                   "Missing Contact Info (Website missing)": weights.missing_contact,
                   "No Social Links (Website missing)": weights.no_social}
        return AuditResult(business_id=request.business_id, analysis=Analysis(analyzed_at=now),
                           lead_score=Score(final_score=min(100, sum(details.values())), scoring_details=details, calculated_at=now))
    parser = WebsiteParser(page.url)
    parser.feed(page.html)
    if parser.email is None:
        match = re.search(r"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}", page.html)
        parser.email = match.group()[:150] if match else None
    https = urlsplit(page.url).scheme == "https"
    phone = (request.phone or "").strip().lower()
    missing_contact = not parser.email and (not phone or phone in {"not available", "not available from provider"})
    title = "".join(parser.title_parts).strip() or None
    technologies = []
    html = page.html.lower()
    for name, markers in {
        "WordPress": ("wp-content", "wp-includes"), "Shopify": ("shopify.theme", "cdn.shopify.com"),
        "Wix": ("static.wixstatic.com",), "Squarespace": ("squarespace.com",),
        "Next.js": ("/_next/static", "_next/data"), "React": ("react-dom", "data-reactroot"),
    }.items():
        if any(marker in html for marker in markers):
            technologies.append(name)
    quality = 100 - (0 if https else 15) - (0 if parser.responsive else 20) - (0 if parser.socials else 15)
    quality -= (20 if missing_contact else 0) + (15 if not title or not parser.description else 0) + (15 if not parser.favicon else 0)
    details = {}
    for condition, label, weight in [
        (not https, "No HTTPS/SSL", weights.no_https), (not parser.responsive, "Poor Mobile Experience", weights.no_responsive),
        (missing_contact, "Missing Contact Information", weights.missing_contact), (not parser.socials, "No Social Media Presence", weights.no_social),
        (0 < request.rating < 4, "Low Customer Rating", weights.low_rating),
    ]:
        if condition:
            details[label] = weight
    return AuditResult(business_id=request.business_id, analysis=Analysis(
        has_https=https, has_ssl=https, mobile_friendly=parser.responsive, responsive=parser.responsive,
        page_speed_score=page_speed_score,
        contact_form_url=parser.contact[:500] if parser.contact else None, detected_email=parser.email,
        whats_app_number=parser.whatsapp, social_links=";".join(sorted(parser.socials)) or None,
        seo_title=title, seo_description=parser.description, favicon_url=parser.favicon[:500] if parser.favicon else None,
        detected_tech_stack=", ".join(technologies) or None, website_quality_score=max(0, quality), analyzed_at=now),
        lead_score=Score(final_score=min(100, sum(details.values())), scoring_details=details, calculated_at=now))
