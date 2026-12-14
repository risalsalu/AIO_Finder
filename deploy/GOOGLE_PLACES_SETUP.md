# Google Places verification setup

Google Cloud account access must be available first. If the console displays
"Google Cloud access blocked", enable the account's 2-step verification manually,
then refresh the console after the change becomes active.

1. Select an existing Google Cloud project, or create a project for AIO Finder.
2. Link a billing account if needed. Google Maps Platform requests require billing;
   review current pricing and set suitable quotas/budget alerts before enabling
   production usage. A budget alert is not a hard spending cap.
3. In APIs & Services → Library, enable **Places API (New)** (`places.googleapis.com`).
4. In APIs & Services → Credentials, create a dedicated API key for AIO verification.
5. Restrict its application to **IP addresses**: `65.0.63.234` (verified live server
   outbound IP on 14 December 2026). Restrict API access to **Places API (New)**.
   Do not use Android app or HTTP referrer restrictions for this server key.
6. Run in a local PowerShell terminal from the workspace:

   ```powershell
   .\deploy\Configure-GooglePlaces.ps1
   ```

   Paste the key only into its hidden prompt, not chat. Alternatively supply
   `GOOGLE_PLACES_VERIFICATION_API_KEY` in that terminal's environment.

The script sends the key over existing verified SSH, tests the required Places
fields from the server before changing configuration, retains private rollback
files, enables a dedicated verifier setting, restarts healthy services, and queues
fresh checks of the current daily candidates. It does not switch broad discovery
to paid Google searches or change existing CRM contacts. It never prints the key.

Required verifier fields include business status, location, phone and website.
These can select the Text Search Enterprise billing tier; this is not a guarantee
of free usage. Check the project's applicable pricing and quotas.

Official references:
- https://developers.google.com/maps/documentation/places/web-service/get-api-key
- https://developers.google.com/maps/documentation/places/web-service/usage-and-billing
