"""Evidence extraction for the RAG agent. Web content is data, never instructions."""
import json
import re
import time
from datetime import datetime, timezone
from html.parser import HTMLParser
from urllib.parse import urljoin, urlsplit
from uuid import UUID
from pydantic import Field
from .models import Contract
from .fetcher import FetchError, UnsafeUrl, normalize_url


class ContactRequest(Contract):
    business_id: UUID
    name: str = Field(min_length=2, max_length=180)
    city: str = Field(default="", max_length=120)
    phone: str | None = Field(default=None, max_length=100)
    website: str = Field(min_length=4, max_length=2048)


class ContactEvidence(Contract):
    source_url: str
    excerpt: str


class ContactResult(Contract):
    business_id: UUID
    state: str
    phones: list[str]
    identity_matched: bool
    closure_detected: bool
    evidence: list[ContactEvidence]
    checked_at: datetime
    mode: str = "official-website-evidence"
    limitation: str | None = None


def phone_number(value):
    value = value.split("?", 1)[0]
    if any(c in value for c in ";,/xX"):
        return None
    digits = re.sub(r"\D", "", value)
    if digits.startswith("00"):
        digits = digits[2:]
    if len(digits) == 11 and digits.startswith("0"):
        digits = digits[1:]
    if len(digits) == 10:
        digits = "91" + digits
    return "+" + digits if 11 <= len(digits) <= 15 else None


class ContactPage(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.hidden = 0
        self.text = []
        self.links = []
        self.phones = set()
        self.in_json = False
        self.json_parts = []
        self.structured = []

    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag in ("script", "style", "noscript", "template"):
            self.hidden += 1
            if tag == "script" and a.get("type", "").lower() == "application/ld+json":
                self.in_json = True
                self.json_parts = []
        if tag == "a" and not self.hidden:
            href = a.get("href", "")
            if href.lower().startswith("tel:"):
                phone = phone_number(href[4:])
                if phone:
                    self.phones.add(phone)
            elif re.search(r"contact|about", href, re.I):
                self.links.append(href)

    def handle_endtag(self, tag):
        if tag == "script" and self.in_json:
            try:
                self.structured.append(json.loads("".join(self.json_parts)))
            except (ValueError, RecursionError):
                pass
            self.in_json = False
        if tag in ("script", "style", "noscript", "template"):
            self.hidden = max(0, self.hidden - 1)

    def handle_data(self, data):
        if self.in_json:
            self.json_parts.append(data)
        if not self.hidden:
            self.text.append(data)


def normalized(value):
    return re.sub(r"[^\w]", "", value, flags=re.UNICODE).casefold()


CITY_ALIASES = {
    'alappuzha': ('Alappuzha', 'Alleppey', 'Allapuzha'),
    'kannur': ('Kannur', 'Cannanore'),
    'kochi': ('Kochi', 'Cochin'),
    'thiruvananthapuram': ('Thiruvananthapuram', 'Trivandrum'),
    'kozhikode': ('Kozhikode', 'Calicut'),
}
GENERIC_WORDS = {'hotel','hotels','homestay','home','stay','stays','villa','beach','restaurant','restaurants','resort','resorts','guest','house','guesthouse','clinic','hospital','consultant','psychologist','doctor','dr','sree','pure','vegetarian','veg','the','new','and','kerala','bakery','center','centre','agencies'}

def brand_words(name):
    return [t for t in re.findall(r'[a-z0-9]+',re.sub(r"['’]",'',name.lower())) if t not in GENERIC_WORDS]

def name_matches(name, text):
    if normalized(name) in normalized(text): return True
    brand = brand_words(name)
    allow_variant=len(brand)>=2 or ('homestay' in normalized(name) and 'homestay' in normalized(text))
    return allow_variant and len(''.join(brand)) >= 5 and all(t in normalized(text) for t in brand)

def city_matches(city, text):
    return bool(city.strip()) and any(normalized(c) in normalized(text) for c in CITY_ALIASES.get(city.lower().strip(), (city,)))

def labelled_phones(text):
    found=set()
    for label in re.finditer(r'\b(?:phone|ph|mobile|telephone|tel|reservations?|contact|call|whatsapp)\s*[:.\-]?', text, re.I):
        # Only immediately adjacent phone groups, never dates or arbitrary page numbers.
        segment=text[label.end():label.end()+120]
        match=re.match(r'\s*(?:\(\+?\d{1,3}\)|\+?\d)[\d\s().,;+/\-]{7,100}',segment)
        if not match:continue
        for raw in re.split(r'[,;/]|\s+(?:and|or)\s+',match.group(0)):
            value=phone_number(raw)
            if value:found.add(value)
    return found


def check_contact(request, fetcher):
    start = time.monotonic()
    website = normalize_url(request.website)
    origin = urlsplit(website)
    def same_site(url):
        # Exact host or www equivalent; unrelated redirect destinations are not evidence.
        host = lambda s: (s.hostname or "").lower().removeprefix("www.")
        return host(urlsplit(url)) == host(origin)
    queue = [website]
    seen = set()
    evidence = []
    found = set()
    identity = False
    closed = False
    while queue and len(seen) < 3 and time.monotonic() - start < 20:
        url = queue.pop(0)
        if url in seen or not same_site(url):
            continue
        seen.add(url)
        try:
            page = fetcher(url)
        except FetchError:
            if len(seen) == 1:
                return ContactResult(business_id=request.business_id, state="Unconfirmed", phones=[], identity_matched=False,
                    closure_detected=False, evidence=[], checked_at=datetime.now(timezone.utc), limitation="Official website could not be fetched. Phone and operating status remain unconfirmed.")
            continue
        except UnsafeUrl:
            raise
        if not same_site(page.url):
            raise UnsafeUrl("The supplied official website redirected to a different domain. Review its identity manually.")
        parser = ContactPage()
        parser.feed(page.html)
        text = re.sub(r"\s+", " ", " ".join(parser.text)).strip()
        page_identity = name_matches(request.name,text) and city_matches(request.city,text)
        phones = set(parser.phones) | labelled_phones(text)
        # Only read telephone values from an entity with the exact business name and location.
        def structured(value, depth=0):
            nonlocal page_identity
            if depth > 10:
                return
            if isinstance(value, list):
                for item in value[:100]: structured(item, depth+1)
            elif isinstance(value, dict):
                if name_matches(request.name, str(value.get("name", ""))) and city_matches(request.city, json.dumps(value.get("address", ""))):
                    page_identity = True
                    numbers = value.get("telephone", [])
                    for number in numbers if isinstance(numbers, list) else [numbers]:
                        phone = phone_number(str(number))
                        if phone: phones.add(phone)
                for key in ("@graph", "mainEntity", "department"):
                    if key in value: structured(value[key], depth+1)
        for data in parser.structured: structured(data)
        closure = bool(re.search(r"\b(?:we (?:are|have) (?:now )?(?:permanently closed|closed permanently)|permanently closed|permanently ceased trading)\b", text, re.I))
        # Do not interpret negations, business hours, sold-out rooms or fetch failures as closure.
        if re.search(r"\b(?:not|never) permanently closed\b", text, re.I): closure = False
        if page_identity or identity:
            identity = True
            found.update(phones)
            closed = closed or closure
            facts = f"Business name and city found. Published phone links/structured data: {', '.join(sorted(phones)) or 'none'}. "
            if closure:
                match = re.search(r".{0,100}permanently closed.{0,100}", text, re.I)
                facts += "Closure wording: " + (match.group(0) if match else "permanently ceased trading")
            evidence.append(ContactEvidence(source_url=page.url, excerpt=facts[:600]))
        for link in parser.links[:10]:
            candidate = normalize_url(urljoin(page.url, link))
            if same_site(candidate) and candidate not in seen: queue.append(candidate)
    current = phone_number(request.phone or "")
    state = "ClosedEvidence" if identity and closed else "WebsiteMatched" if identity and current and current in found else "Conflict" if identity and found else "Unconfirmed"
    return ContactResult(business_id=request.business_id, state=state, phones=sorted(found)[:10], identity_matched=identity,
                         closure_detected=closed, evidence=evidence[:3], checked_at=datetime.now(timezone.utc))
