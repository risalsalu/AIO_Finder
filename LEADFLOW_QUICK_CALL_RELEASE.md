# AIO LeadFlow 2.0.2 — quick calls

Added a native **Call now** action directly to CRM lead cards (list and pipeline board), follow-up lead cards, and Daily Leads/discovery/business results. Available for usable phone numbers; absent for email-only, missing or malformed contacts.

The button opens Android's existing `ACTION_DIAL` integration with the number prefilled. The user starts the call in the dialer. It does not request direct-call permission, update CRM status or record an unverified call outcome. Formatting characters are removed while preserving an international `+` prefix. Missing dialer applications produce a recoverable inline error.

Version `2.0.2+4`; same Android package and release signing identity as previous builds. Install over the existing application.

Validation: Flutter analysis clean; all 44 automated tests passed, including normalized dialer arguments, avoiding accidental lead navigation, handling missing dialer apps, and hiding actions for invalid/missing contacts. The existing Android integration dispatches `tel:` through `ACTION_DIAL`. This update has not been tested by making a phone call on a physical device.
