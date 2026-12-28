# Annapurna Rice Mill — Retail & Wholesale Order, Dispatch & Credit-Ledger Platform

Full-stack **ASP.NET Core 8 Web API** (Clean Architecture + PostgreSQL + SignalR + Hangfire) and **Angular 19 Standalone SPA** (Bootstrap 5 + Chart.js) with **eSewa ePay v2**, **Cash on Delivery**, **Credit/Udharo Ledger (`Khata`)**, **Dispatch Tracking**, **PDF Invoices/Challans/Receipts**, **Logo & Receipt Uploads**, and **OTP + Google OAuth**.

## Repository Layout
```
ricemill/
├── backend/
│   ├── RiceMill.sln
│   ├── Dockerfile
│   └── src/
│       ├── RiceMill.Domain/          # Entities & enums
│       ├── RiceMill.Application/     # DTOs, interfaces, services, validators
│       ├── RiceMill.Infrastructure/  # EF Core Npgsql, eSewa, MailKit, QuestPDF, Hangfire, Seeder
│       └── RiceMill.API/             # Controllers, SignalR hub, Program.cs, config
├── frontend/
│   ├── public/_redirects             # SPA fallback for Cloudflare Pages
│   └── src/app/                      # Standalone components, services, guards
├── .github/workflows/ci.yml          # CI build workflow
├── .env.example                      # Required environment variables template
└── .gitignore
```

## Quick Start (Local)

### 1. Backend
```bash
cd backend
# Create appsettings.Development.json with your PostgreSQL connection string and a 32+ char Jwt:Key
dotnet restore RiceMill.sln
dotnet ef migrations add InitialCreate --project src/RiceMill.Infrastructure --startup-project src/RiceMill.API
dotnet run --project src/RiceMill.API
```
- API runs at `http://localhost:5080`
- Swagger UI at `http://localhost:5080/swagger`
- Hangfire Dashboard at `http://localhost:5080/hangfire` (Admin role only)
- Dev emails are written as `.eml` files to `backend/src/RiceMill.API/mail-outbox/` when `Smtp:Host` is empty.

**Default seeded accounts** (override via `Seed__AdminEmail` / `Seed__AdminPassword`):
- Admin: `admin@ricemill.local` / `Admin@12345`
- Buyer (credit approved, limit Rs. 250,000): `buyer@ricemill.local` / `Buyer@12345`

### 2. Frontend
```bash
cd frontend
npm install
npm start
```
- Runs at `http://localhost:4200`

## Deployment

### Backend → Render (Docker)
1. Push this repo to GitHub.
2. Provision a PostgreSQL database (Neon / Supabase / Render Postgres).
3. On Render, create a **Web Service** pointing to `backend/Dockerfile` (root dir: `backend`).
4. Add every variable from `.env.example` in Render's **Environment** tab.

### Frontend → Cloudflare Pages
1. In `frontend/src/environments/environment.prod.ts`, set `apiUrl` to your Render backend URL.
2. In Cloudflare Pages, connect the GitHub repo:
   - Root directory: `frontend`
   - Build command: `npm run build`
   - Output directory: `dist/ricemill/browser`
3. `frontend/public/_redirects` (`/* /index.html 200`) is copied automatically so refreshing any route works.

## Key Security Features
- Atomic stock deduction in **kg** inside PostgreSQL transactions using `SELECT ... FOR UPDATE`
- Server-side eSewa HMAC-SHA256 signing + mandatory status API verification
- 6-digit hashed OTP with 10-minute expiry, resend cooldown, and max attempt lockout
- Short-lived JWT access tokens + rotating HttpOnly refresh tokens with reuse detection
- Role-based Admin access (`[Authorize(Roles = "Admin")]`), rate limiting, security headers, and full audit logs
- Strict `.gitignore` blocking `.env`, `appsettings.Development.json`, `uploads/`, and `mail-outbox/`
