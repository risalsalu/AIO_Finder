# Local Lead AI: Run & Login Instructions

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
