from datetime import datetime
from uuid import UUID

from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel


class Contract(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, extra="forbid", allow_inf_nan=False)


class Weights(Contract):
    no_website: float = Field(default=30, ge=0, le=100)
    no_https: float = Field(default=15, ge=0, le=100)
    no_responsive: float = Field(default=15, ge=0, le=100)
    missing_contact: float = Field(default=20, ge=0, le=100)
    no_social: float = Field(default=10, ge=0, le=100)
    low_rating: float = Field(default=10, ge=0, le=100)


class AuditRequest(Contract):
    business_id: UUID
    website: str | None = Field(default=None, max_length=2048)
    phone: str | None = Field(default=None, max_length=100)
    rating: float = Field(default=0, ge=0, le=5)
    weights: Weights = Field(default_factory=Weights)


class Analysis(Contract):
    has_https: bool = False
    has_ssl: bool = False
    mobile_friendly: bool = False
    responsive: bool = False
    page_speed_score: float | None = None  # Not measured by an HTML audit.
    contact_form_url: str | None = None
    detected_email: str | None = None
    whats_app_number: str | None = Field(default=None, alias="whatsAppNumber")
    social_links: str | None = None
    seo_title: str | None = None
    seo_description: str | None = None
    favicon_url: str | None = None
    detected_tech_stack: str | None = None
    website_quality_score: float = Field(default=0, ge=0, le=100)
    analyzed_at: datetime


class Score(Contract):
    final_score: float = Field(ge=0, le=100)
    scoring_details: dict[str, float]
    calculated_at: datetime


class AuditResult(Contract):
    business_id: UUID
    analysis: Analysis
    lead_score: Score
    mode: str = "deterministic"
