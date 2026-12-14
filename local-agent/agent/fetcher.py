"""Bounded HTTP fetches with DNS pinning and public-address-only redirects.

The service credential is never sent to websites. System proxies are not used.
"""
import http.client
import ipaddress
import socket
import ssl
import time
from dataclasses import dataclass
from urllib.parse import urljoin, urlsplit, urlunsplit

MAX_BYTES = 2 * 1024 * 1024
MAX_SECONDS = 15


class UnsafeUrl(ValueError):
    pass


class FetchError(RuntimeError):
    pass


@dataclass
class Page:
    url: str
    html: str


def normalize_url(value: str) -> str:
    value = value.strip()
    if "://" not in value:
        value = "https://" + value
    try:
        parts = urlsplit(value)
        port = parts.port
    except ValueError as exc:
        raise UnsafeUrl("Invalid website URL.") from exc
    if parts.scheme not in ("http", "https") or not parts.hostname or parts.username or parts.password:
        raise UnsafeUrl("Only HTTP(S) websites without embedded credentials are allowed.")
    if port not in (None, 80, 443):
        raise UnsafeUrl("Only web ports 80 and 443 are allowed.")
    if any(ord(character) < 33 or ord(character) == 127 for character in value):
        raise UnsafeUrl("Invalid characters in website URL.")
    return urlunsplit((parts.scheme, parts.netloc, parts.path or "/", parts.query, ""))


def public_addresses(host: str, port: int) -> list[str]:
    try:
        addresses = list(dict.fromkeys(item[4][0] for item in socket.getaddrinfo(host, port, type=socket.SOCK_STREAM)))
    except OSError as exc:
        raise FetchError("Website DNS lookup failed.") from exc
    if not addresses or any(not ipaddress.ip_address(address).is_global for address in addresses):
        raise UnsafeUrl("Private, loopback, link-local, and reserved addresses are blocked.")
    return addresses


def fetch_page(value: str, max_seconds: float = MAX_SECONDS) -> Page:
    deadline = time.monotonic() + max_seconds
    url = normalize_url(value)
    try:
        for _ in range(4):
            parts = urlsplit(url)
            host = parts.hostname.encode("idna").decode("ascii")
            port = parts.port or (443 if parts.scheme == "https" else 80)
            addresses = public_addresses(host, port)
            remaining = deadline - time.monotonic()
            if remaining <= 0:
                raise FetchError("Website fetch timed out.")
            # Connect directly to the validated IP; preserve the hostname for Host and TLS.
            sock = socket.create_connection((addresses[0], port), timeout=remaining)
            connection = http.client.HTTPConnection(host, port, timeout=remaining)
            try:
                if parts.scheme == "https":
                    sock = ssl.create_default_context().wrap_socket(sock, server_hostname=host)
                connection.sock = sock
                path = urlunsplit(("", "", parts.path or "/", parts.query, ""))
                connection.request("GET", path, headers={"User-Agent": "LocalLeadAi-Agent/1.0", "Accept": "text/html,application/xhtml+xml", "Accept-Encoding": "identity"})
                response = connection.getresponse()
                if response.status in (301, 302, 303, 307, 308):
                    location = response.getheader("Location")
                    if not location:
                        raise FetchError("Website redirect has no destination.")
                    url = normalize_url(urljoin(url, location))
                    continue
                if response.status < 200 or response.status >= 300:
                    raise FetchError(f"Website returned HTTP {response.status}.")
                if response.headers.get_content_type() not in ("text/html", "application/xhtml+xml"):
                    raise FetchError("Website did not return HTML.")
                if response.getheader("Content-Encoding", "identity").lower() != "identity":
                    raise FetchError("Compressed responses are not accepted.")
                chunks = bytearray()
                while True:
                    remaining = deadline - time.monotonic()
                    if remaining <= 0:
                        raise FetchError("Website fetch timed out.")
                    sock.settimeout(remaining)
                    chunk = response.read1(min(65536, MAX_BYTES + 1 - len(chunks)))
                    if not chunk:
                        break
                    chunks.extend(chunk)
                    if len(chunks) > MAX_BYTES:
                        raise FetchError("Website HTML exceeds the 2 MiB limit.")
                encoding = response.headers.get_content_charset() or "utf-8"
                try:
                    html = chunks.decode(encoding, errors="replace")
                except LookupError:
                    html = chunks.decode("utf-8", errors="replace")
                return Page(url, html)
            finally:
                connection.close()
                sock.close()
        raise FetchError("Website redirected too many times.")
    except (UnsafeUrl, FetchError):
        raise
    except (OSError, http.client.HTTPException, UnicodeError, ValueError) as exc:
        raise FetchError("Website could not be fetched securely.") from exc
