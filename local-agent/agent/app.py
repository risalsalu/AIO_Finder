import hmac
import os
import threading
from collections.abc import Callable

from fastapi import Depends, FastAPI, HTTPException, Request
from fastapi.security import HTTPAuthorizationCredentials, HTTPBearer
from starlette.middleware.trustedhost import TrustedHostMiddleware

from .audit import audit_website, fetch_pagespeed_score
from .fetcher import FetchError, Page, UnsafeUrl, fetch_page
from .models import AuditRequest, AuditResult
from .contacts import ContactRequest, ContactResult, check_contact
from .discovery import DiscoveryRequest, DiscoveryResult, discover_contact
from .public_sources import PublicSearch
from .rag import (
    SalesDraftRequest,
    SalesDraftResult,
    LeadPitchRequest,
    LeadPitchResult,
    ParseSearchRequest,
    ParseSearchResult,
    RagLimit,
    RagRequest,
    RagResult,
    RagService,
    RagUnavailable,
    SummarizeNotesRequest,
    SummarizeNotesResult,
)


def create_app(
    api_key: str | None = None,
    page_fetcher: Callable[[str], Page] = fetch_page,
    pagespeed_fetcher: Callable[[str], float | None] = fetch_pagespeed_score,
) -> FastAPI:
    key = api_key or os.environ.get("LOCAL_AGENT_API_KEY", "")
    if len(key) < 32 or any(not "!" <= character <= "~" for character in key):
        raise RuntimeError("Set LOCAL_AGENT_API_KEY to a random ASCII secret of at least 32 characters.")
    app = FastAPI(title="Local Lead AI Agent", version="1.0.0", docs_url=None, redoc_url=None, openapi_url=None)
    app.add_middleware(TrustedHostMiddleware, allowed_hosts=["127.0.0.1", "localhost", "[::1]"])
    bearer = HTTPBearer(auto_error=False)
    slots = threading.BoundedSemaphore(4)
    rag = RagService()
    app.state.rag = rag

    @app.middleware("http")
    async def bound_requests(request: Request, call_next):
        # Browser pages have no reason to call the agent directly, including same-host pages.
        if request.headers.get("origin"):
            from starlette.responses import JSONResponse
            return JSONResponse({"detail": "Browser origins are not allowed."}, status_code=403)
        body = bytearray()
        async for chunk in request.stream():
            body.extend(chunk)
            if len(body) > 16384:
                from starlette.responses import JSONResponse
                return JSONResponse({"detail": "Request exceeds the 16 KiB limit."}, status_code=413)
        # Cache the bounded body for Starlette's wrapped receive and FastAPI's JSON parser.
        request._body = bytes(body)
        return await call_next(request)

    def authenticate(credentials: HTTPAuthorizationCredentials | None = Depends(bearer)):
        if credentials is None or not hmac.compare_digest(credentials.credentials.encode(), key.encode()):
            raise HTTPException(status_code=401, detail="Invalid service credential.", headers={"WWW-Authenticate": "Bearer"})

    @app.get("/health")
    def health():
        return {"status": "ok", "service": "local-lead-agent", "version": "1.0.0"}

    @app.get("/v1/capabilities", dependencies=[Depends(authenticate)])
    def capabilities():
        tools = ["website_audit", "official_contact_check", "automatic_contact_discovery"]
        if rag.enabled and rag.key:
            tools.append("rag_answer")
        return {"mode": "deterministic", "tools": tools, "contractVersion": 1, "rag": rag.status()}

    @app.get("/v1/rag/status", dependencies=[Depends(authenticate)])
    def rag_status():
        return rag.status()

    @app.post("/v1/contacts/check", response_model=ContactResult, dependencies=[Depends(authenticate)])
    def contacts(request: ContactRequest):
        if not slots.acquire(blocking=False):
            raise HTTPException(status_code=429, detail="Agent is busy; retry later.")
        try:
            contact_fetcher = (lambda url: fetch_page(url, max_seconds=6)) if page_fetcher is fetch_page else page_fetcher
            return check_contact(request, contact_fetcher)
        except UnsafeUrl as exc:
            raise HTTPException(status_code=422, detail=str(exc)) from None
        except FetchError as exc:
            raise HTTPException(status_code=502, detail=str(exc)) from None
        finally:
            slots.release()

    @app.post("/v1/contacts/discover", response_model=DiscoveryResult, dependencies=[Depends(authenticate)])
    def discover(request: DiscoveryRequest):
        if not slots.acquire(blocking=False):
            raise HTTPException(status_code=429, detail="Agent is busy; retry later.")
        try:
            fetcher = (lambda url: fetch_page(url, max_seconds=5)) if page_fetcher is fetch_page else page_fetcher
            return discover_contact(request, fetcher)
        finally:
            slots.release()

    @app.post("/v1/public/discover", dependencies=[Depends(authenticate)])
    def public_discover(request: PublicSearch):
        from .public_sources import discover
        try: return discover(request, lambda url: fetch_page(url, max_seconds=5))
        except FetchError as exc: raise HTTPException(status_code=503, detail=str(exc)) from None

    @app.post("/v1/public/verify", dependencies=[Depends(authenticate)])
    def public_verify(request: DiscoveryRequest):
        from .public_sources import verify
        try: return verify(request, lambda url: fetch_page(url, max_seconds=5))
        except FetchError as exc: raise HTTPException(status_code=503, detail=str(exc)) from None

    @app.post("/v1/rag/answer", response_model=RagResult, dependencies=[Depends(authenticate)])
    def rag_answer(request: RagRequest):
        try:
            return rag.answer(request)
        except RagLimit as exc:
            raise HTTPException(status_code=429, detail=str(exc)) from None
        except RagUnavailable as exc:
            raise HTTPException(status_code=503, detail=str(exc)) from None
        except ValueError:
            raise HTTPException(status_code=422, detail="Invalid retrieval evidence.") from None

    @app.post("/v1/rag/sales-draft", response_model=SalesDraftResult, dependencies=[Depends(authenticate)])
    def sales_draft(request: SalesDraftRequest):
        try:
            return rag.sales_draft(request)
        except RagLimit as exc:
            raise HTTPException(status_code=429, detail=str(exc)) from None
        except RagUnavailable as exc:
            raise HTTPException(status_code=503, detail=str(exc)) from None
        except ValueError:
            raise HTTPException(status_code=422, detail="Invalid sales evidence.") from None

    @app.post("/v1/rag/lead-pitch", response_model=LeadPitchResult, dependencies=[Depends(authenticate)])
    def rag_lead_pitch(request: LeadPitchRequest):
        try:
            return rag.generate_lead_pitch(request)
        except RagLimit as exc:
            raise HTTPException(status_code=429, detail=str(exc)) from None
        except RagUnavailable as exc:
            raise HTTPException(status_code=503, detail=str(exc)) from None

    @app.post("/v1/rag/summarize-notes", response_model=SummarizeNotesResult, dependencies=[Depends(authenticate)])
    def rag_summarize_notes(request: SummarizeNotesRequest):
        try:
            return rag.summarize_notes(request)
        except RagLimit as exc:
            raise HTTPException(status_code=429, detail=str(exc)) from None
        except RagUnavailable as exc:
            raise HTTPException(status_code=503, detail=str(exc)) from None

    @app.post("/v1/rag/parse-search", response_model=ParseSearchResult, dependencies=[Depends(authenticate)])
    def rag_parse_search(request: ParseSearchRequest):
        try:
            return rag.parse_search(request)
        except RagLimit as exc:
            raise HTTPException(status_code=429, detail=str(exc)) from None
        except RagUnavailable as exc:
            raise HTTPException(status_code=503, detail=str(exc)) from None

    @app.post("/v1/audits/website", response_model=AuditResult, dependencies=[Depends(authenticate)])
    def audit(request: AuditRequest):
        if not slots.acquire(blocking=False):
            raise HTTPException(status_code=429, detail="Agent is busy; retry later.")
        try:
            page = page_fetcher(request.website) if request.website and request.website.strip() else None
            speed = pagespeed_fetcher(page.url) if page is not None else None
            return audit_website(request, page, page_speed_score=speed)
        except UnsafeUrl as exc:
            raise HTTPException(status_code=422, detail=str(exc)) from exc
        except FetchError as exc:
            raise HTTPException(status_code=502, detail=str(exc)) from exc
        finally:
            slots.release()

    return app
