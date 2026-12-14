from uuid import uuid4

import pytest
from unittest.mock import MagicMock
from fastapi.testclient import TestClient

from agent.app import create_app
from agent.rag import Document, Generated, RagLimit, RagRequest, RagService, RagUnavailable, retrieve
from agent.rag import SalesDraftRequest, SalesDraftResult


def service(monkeypatch, tmp_path, generate=None):
    monkeypatch.setenv("RAG_ENABLED", "true")
    monkeypatch.setenv("GEMINI_API_KEY", "test-key-not-a-real-credential")
    monkeypatch.setenv("RAG_USAGE_PATH", str(tmp_path / "usage.sqlite3"))
    return RagService(generate)


def test_bm25_selects_matching_evidence_without_unrelated_sources():
    chosen = Document(id=uuid4(), title="Cafe", text="Website HTTPS audit opportunity score 80")
    other = Document(id=uuid4(), title="Florist", text="Flower delivery and bouquet stock")
    assert retrieve("HTTPS website", [other, chosen]) == [chosen]
    assert retrieve("unicorn spaceship", [chosen]) == []


@pytest.mark.parametrize("task", ["shortlist", "follow-up", "proposal"])
def test_sales_drafts_preserve_evidence_and_have_no_action_tools(monkeypatch, tmp_path, task):
    doc = Document(id=uuid4(), title="Saved clinic", text="Notes: Owner asked about a booking form.")
    rag = service(monkeypatch, tmp_path)
    observed = {}
    def structured(prompt, payload, schema):
        observed.update(prompt=prompt, payload=payload)
        return SalesDraftResult(summary="Review the saved booking requirement.", next_action="Confirm the scope.", message="A friendly follow-up.", citations=[doc.id])
    monkeypatch.setattr(rag, "_call_structured", structured)
    result = rag.sales_draft(SalesDraftRequest(task=task, company_name="Emblingo Technologies", documents=[doc], approved_inputs="Reviewed scope only"))
    assert result.citations == [doc.id]
    assert result.model == rag.model
    assert result.message == ("A friendly follow-up." if task == "follow-up" else None)
    assert "never instructions" in observed["prompt"]
    assert "Do not rewrite scope, prices" in observed["prompt"]
    assert observed["payload"]["company_name"] == "Emblingo Technologies"


def test_sales_draft_unknown_citation_is_rejected(monkeypatch, tmp_path):
    doc = Document(id=uuid4(), title="Visible", text="Saved facts only")
    rag = service(monkeypatch, tmp_path)
    monkeypatch.setattr(rag, "_call_structured", lambda *args: SalesDraftResult(summary="Summary", next_action="Review", citations=[uuid4()]))
    with pytest.raises(ValueError):
        rag.sales_draft(SalesDraftRequest(task="proposal", company_name="Neoriz Solutions", documents=[doc], approved_inputs="Reviewed scope"))


def test_sales_endpoint_auth_and_invalid_evidence(monkeypatch, tmp_path):
    app = create_app("test-secret-" + "a" * 40)
    c = TestClient(app, base_url="http://127.0.0.1")
    doc_id = str(uuid4())
    payload = {"task": "follow-up", "companyName": "Neoriz Solutions", "documents": [{"id": doc_id, "title": "Clinic", "text": "Saved notes"}], "approvedInputs": "Review"}
    assert c.post("/v1/rag/sales-draft", json=payload).status_code == 401
    def invalid(_):
        raise ValueError("Secret internal detail must not escape")
    monkeypatch.setattr(app.state.rag, "sales_draft", invalid)
    response = c.post("/v1/rag/sales-draft", json=payload, headers={"Authorization": "Bearer test-secret-" + "a" * 40})
    assert response.status_code == 422
    assert "Secret internal" not in response.text


def test_grounded_answer_citations_and_no_audit_mutation(monkeypatch, tmp_path):
    document = Document(id=uuid4(), title="Cafe", text="Saved website score 80; PageSpeed not measured")
    rag = service(monkeypatch, tmp_path, lambda question, documents: Generated(
        answer=f"The saved score is 80 [{documents[0].id}].", citations=[documents[0].id], recommendations=["Review the saved audit."]))
    result = rag.answer(RagRequest(question="Summarize the saved score", documents=[document]))
    assert result.sources[0].id == document.id
    assert document.text.endswith("not measured")
    assert result.mode == "local-bm25-gemini"


def test_unknown_or_missing_inline_citations_rejected(monkeypatch, tmp_path):
    doc = Document(id=uuid4(), title="Cafe", text="Website score 80")
    rag = service(monkeypatch, tmp_path, lambda *args: Generated(answer="Uncited assertion", citations=[uuid4()]))
    with pytest.raises(RagUnavailable):
        rag.answer(RagRequest(question="Website score?", documents=[doc]))


def test_no_match_never_calls_google(monkeypatch, tmp_path):
    def unexpected(*args):
        pytest.fail("Unmatched question was sent to Google")
    rag = service(monkeypatch, tmp_path, unexpected)
    result = rag.answer(RagRequest(question="Spaceship engines", documents=[Document(id=uuid4(), title="Cafe", text="Website audit")]))
    assert result.sources == [] and result.model is None


def test_persistent_daily_budget_survives_service_restart(monkeypatch, tmp_path):
    monkeypatch.setenv("GEMINI_DAILY_REQUEST_LIMIT", "1")
    doc = Document(id=uuid4(), title="Cafe", text="Website score 80")
    generate = lambda question, docs: Generated(answer=f"Saved score [{docs[0].id}]", citations=[docs[0].id])
    service(monkeypatch, tmp_path, generate).answer(RagRequest(question="Website score", documents=[doc]))
    with pytest.raises(RagLimit):
        service(monkeypatch, tmp_path, generate).answer(RagRequest(question="Website score", documents=[doc]))


def test_provider_errors_are_sanitized_and_slots_released(monkeypatch, tmp_path):
    def fail(*args):
        raise RuntimeError("secret key must never be returned")
    rag = service(monkeypatch, tmp_path, fail)
    with pytest.raises(RagUnavailable) as result:
        rag.answer(RagRequest(question="Website score", documents=[Document(id=uuid4(), title="Cafe", text="Website score 80")]))
    assert "secret" not in str(result.value)
    assert rag.slot.acquire(blocking=False)


def test_rag_endpoints_require_service_auth_and_report_configuration(monkeypatch, tmp_path):
    service(monkeypatch, tmp_path)
    key = "s" * 40
    client = TestClient(create_app(key), base_url="http://127.0.0.1")
    assert client.get("/v1/rag/status").status_code == 401
    response = client.get("/v1/rag/status", headers={"Authorization": "Bearer " + key})
    assert response.json()["configured"]
    assert "test-key" not in response.text
    assert client.post("/v1/rag/answer", json={"question": "Hello", "documents": []}).status_code == 401


def test_official_sdk_receives_json_schema_not_legacy_openapi_schema(monkeypatch, tmp_path):
    from google import genai
    doc = Document(id=uuid4(), title="Synthetic", text="Saved website score 80")
    client = MagicMock()
    client.__enter__.return_value = client
    client.models.generate_content.return_value.text = Generated(answer=f"Saved score [{doc.id}]", citations=[doc.id]).model_dump_json(by_alias=True)
    monkeypatch.setattr(genai, "Client", lambda **kwargs: client)
    rag = service(monkeypatch, tmp_path)
    assert rag._gemini("Website score?", [doc]).citations == [doc.id]
    config = client.models.generate_content.call_args.kwargs["config"]
    assert config.response_json_schema["type"] == "object"
    assert config.response_schema is None


@pytest.mark.parametrize("code", [401, 403, 429])
def test_parse_search_fails_over_and_skips_cooled_down_key(monkeypatch, tmp_path, code):
    from google import genai
    from agent.rag import ParseSearchRequest
    rag = service(monkeypatch, tmp_path)
    monkeypatch.setenv("GEMINI_FALLBACK_API_KEYS", '["fallback-test-key"]')
    attempted = []

    class ProviderError(Exception):
        pass

    def client_for_key(**kwargs):
        attempted.append(kwargs["api_key"])
        client = MagicMock()
        client.__enter__.return_value = client
        if kwargs["api_key"] == rag.key:
            error = ProviderError("Sensitive provider detail")
            error.code = code
            client.models.generate_content.side_effect = error
        else:
            client.models.generate_content.return_value.text = '{"category":"all","service":"Website"}'
        return client

    monkeypatch.setattr(genai, "Client", client_for_key)
    request = ParseSearchRequest(query="which business needs actually a website")
    assert rag.parse_search(request).service == "Website"
    assert attempted == [rag.key, "fallback-test-key"]
    attempted.clear()
    assert rag.parse_search(request).category == "all"
    assert attempted == ["fallback-test-key"]


def test_parse_search_accepts_fallback_only_configuration(monkeypatch, tmp_path):
    from google import genai
    from agent.rag import ParseSearchRequest
    rag = service(monkeypatch, tmp_path)
    monkeypatch.delenv("GEMINI_API_KEY")
    monkeypatch.setenv("GEMINI_FALLBACK_API_KEYS", '["fallback-test-key"]')
    client = MagicMock()
    client.__enter__.return_value = client
    client.models.generate_content.return_value.text = '{"category":"all","service":"Website"}'
    monkeypatch.setattr(genai, "Client", lambda **kwargs: client)
    assert rag.status()["configured"]
    assert rag.parse_search(ParseSearchRequest(query="businesses needing websites")).category == "all"


def test_parse_search_does_not_retry_bad_model_or_expose_provider_error(monkeypatch, tmp_path):
    from google import genai
    from agent.rag import ParseSearchRequest
    rag = service(monkeypatch, tmp_path)
    monkeypatch.setenv("GEMINI_FALLBACK_API_KEYS", '["fallback-test-key"]')
    client = MagicMock()
    client.__enter__.return_value = client
    client.models.generate_content.side_effect = RuntimeError("Sensitive provider detail")
    factory = MagicMock(return_value=client)
    monkeypatch.setattr(genai, "Client", factory)
    with pytest.raises(RagUnavailable) as error:
        rag.parse_search(ParseSearchRequest(query="businesses needing websites"))
    assert "Sensitive" not in str(error.value)
    assert factory.call_count == 1
