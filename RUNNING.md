# Local Lead AI: Run & Login Instructions

## Security and verification updates

- Public registrations always receive the User role. Users can access only their assigned leads; admins can access all leads and reassign them.
- The accounts listed below and sample businesses are seeded only in Development. Sample records are demo fixtures, not verified directory data.
- Production requires `Jwt__Secret` containing at least 32 bytes. The bundled signing key is development-only. Existing sessions must log in again after this update.
- Password recovery uses random, hashed, single-use tokens expiring after 15 minutes. In Development, delivery writes a JSON message under `backend/src/LocalLeadAi.Api/.local-mail/`. This private, gitignored mailbox is never served through the API or exposed in admin logs. Copy the token into the reset form. Production supports SMTP delivery when `PasswordReset:Smtp:Host` and `PasswordReset:Smtp:From` are configured (`SmtpPasswordResetDelivery`), and otherwise issues no tokens until configured.
- Password recovery revokes refresh tokens and invalidates earlier access tokens. Concurrent reset attempts are protected by optimistic concurrency.
- Current discovery scrapers preserve missing addresses, ratings, and review counts. Standard Overpass categories use provider tags, Google provider errors trigger fallback, and total search-provider failures return HTTP 503 without writing an empty cache entry. Previously generated datasets and reports may contain invented values and must be regenerated before use. They have not been rewritten or independently verified.
- The API's PDF export uses installed Windows fonts. Other operating systems require a PDFsharp font resolver.

### Checks

```powershell
dotnet restore backend/LocalLeadAi.slnx --configfile backend/NuGet.Config
dotnet build backend/LocalLeadAi.slnx --no-restore
dotnet test backend/tests/LocalLeadAi.UnitTests/LocalLeadAi.UnitTests.csproj --no-restore
# Optional live-provider checks (requires public API access):
dotnet test backend/tests/LocalLeadAi.IntegrationTests/LocalLeadAi.IntegrationTests.csproj --no-restore
# Requires PowerShell 7 and a running SQL Server LocalDB instance:
./backend/scripts/SmokeTest.ps1
npm --prefix frontend install
npm --prefix frontend run lint
npm --prefix frontend run build
npm --prefix frontend test
npm --prefix business-discovery test
```

The smoke test starts the built API on localhost:5088, creates and removes its own temporary database, and verifies authentication, cached discovery, CRM operations, Hangfire auditing, exports, isolation, and recovery. Provider data is a controlled fixture; the smoke test does not establish Google Places or Overpass availability. Logs go to the gitignored `.smoke/` directory. Frontend helper tests require Node.js 22.18+ (verified on Node.js 24).

### Local Python agent direction

The local FastAPI agent is implemented. Run `./Start-Local.ps1` from the repository root to start it and the .NET backend with a shared generated service credential. The agent runs website audits; .NET retains authentication, ownership checks, Hangfire, and persistence. The Admin page shows the agent connection status. See [local-agent/README.md](local-agent/README.md) for setup, configuration, the contract, and the real two-service smoke test. Ordinary backend startup keeps the built-in analyzer unless `LocalAgent__Enabled=true` and a service key are configured.

Resolved/updated notes: legacy Node XML workbook exports now use `.xls` instead of `.xlsx`; Map Search and Service Discovery support free-text keywords and `"all"` business queries; the top navbar surfaces an in-app due-reminder badge linking to `/follow-ups`; and `local-agent` supports optional mobile PageSpeed checks when `PAGESPEED_ENABLED=true`.

Verification on 2026-12-09: backend build, frontend build/lint, 18 backend regression tests, 37 scraper tests, two frontend HTML-safety tests, and the isolated HTTP smoke flow passed. Live reverse geocoding passed. Live Overpass checks failed with non-JSON responses, gateway errors, and timeouts; live business discovery remains dependent on provider availability. Google Places was exercised with a stubbed provider, not a live billed request. The browser UI was not manually exercised.

This guide provides step-by-step instructions to get the **Local Lead AI** application up and running locally, and details the pre-configured credentials you can use to log in.

---

## 🛠️ Step 1: Start the Local Database

The application is configured to use **SQL Server LocalDB** as its database provider. 

1. Open **PowerShell** or **Command Prompt**.
2. Start the LocalDB instance:
   ```powershell
   sqllocaldb start MSSQLLocalDB
   ```
3. To verify that it's running, you can run:
   ```powershell
   sqllocaldb info MSSQLLocalDB
   ```

---

## ⚙️ Step 2: Run the Backend API

The backend is built with **ASP.NET Core (.NET 8)**. It handles database migrations and seeds the database automatically upon startup.

1. Navigate to the backend directory:
   ```powershell
   cd backend
   ```
2. Build and start the backend Web API project:
   ```powershell
   dotnet run --project src/LocalLeadAi.Api/LocalLeadAi.Api.csproj
   ```
3. The server will start and output logs. It runs on:
   - **HTTP**: `http://localhost:5000`
   - **HTTPS**: `https://localhost:5001`
4. You can verify that it is running by visiting the Swagger API documentation page in your browser:
   👉 [http://localhost:5000/swagger](http://localhost:5000/swagger)

---

## 💻 Step 3: Run the Frontend Application

The frontend is a **React** application built with **TypeScript**, **Vite**, and **Tailwind CSS**.

1. Open a new terminal window/tab.
2. Navigate to the frontend directory:
   ```powershell
   cd frontend
   ```
3. Start the Vite development server:
   ```powershell
   npm run dev
   ```
4. The frontend will be available at:
   👉 [http://localhost:5173](http://localhost:5173)

---

## 🔑 Step 4: Login Credentials

Once the frontend page loads, you can log in using one of the pre-seeded user accounts.

### 👑 Admin User (Full Access)
* **Email:** `admin@localleadai.com`
* **Password:** `AdminPass123!`

### 👤 Regular User
* **Email:** `user@localleadai.com`
* **Password:** `UserPass123!`

---

## 🔍 Troubleshooting

* **Vite API Connection Issues**: The frontend is pre-configured to communicate with the backend at `http://localhost:5000`. If you change the backend port, update the API URL in `frontend/src/lib/axios.ts` or set the `VITE_API_URL` environment variable.
* **Database Connection Issues**: Make sure SQL Server LocalDB is started. The connection string in `backend/src/LocalLeadAi.Api/appsettings.json` points to `(localdb)\mssqllocaldb`.
