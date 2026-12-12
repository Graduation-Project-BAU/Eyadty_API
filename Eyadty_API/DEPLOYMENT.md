# Neon + Render deployment

The application supports two separate databases. Visual Studio's existing Development profiles keep SQL Server and the existing migrations. Production uses PostgreSQL. Nothing in deployment copies, replaces, drops, or migrates data in the local SQL Server database.

## 1. Neon

Create a PostgreSQL database in Neon. Copy both connection strings from **Connect**:

- **Pooled** connection: `ConnectionStrings__PostgreSql` (runtime requests).
- **Direct** connection, with connection pooling turned off: `ConnectionStrings__Migrations` (schema migrations).

Both native Npgsql strings (`Host=...;Database=...;Username=...;Password=...;SSL Mode=VerifyFull`) and Neon's `postgresql://...` URLs are accepted. Keep TLS enabled for Neon. These values belong in Render's secret environment variables, never in Git or the frontend.

PostgreSQL has its own initial migration in `Migrations/Postgres`, separate from all existing SQL Server migrations. On Production startup, pending PostgreSQL migrations run using the direct connection before roles and the first administrator are initialized. Repeated startups preserve existing records. `Database__MigrateOnStartup=false` disables automatic migration after a separate migration process has been arranged.

This creates a new cloud database. Existing local patients, appointments, doctors, and accounts are **not automatically copied**. Exporting existing records requires a separate, verified data-transfer operation; keep the local database as-is.

## 2. Backend Render service

Repository: `Graduation-Project-BAU/Eyadty_API`, branch `master`.

Create a Render Blueprint using **Blueprint Path `Eyadty_API/render.yaml`**. Alternatively create a Docker web service with:

- Root directory: `Eyadty_API`
- Dockerfile: `./Dockerfile`
- Docker context: `.`
- Health check: `/health/ready`

Set the prompted environment variables:

| Variable | Value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Database__Provider` | `PostgreSql` |
| `Database__MigrateOnStartup` | `true` |
| `ConnectionStrings__PostgreSql` | Neon pooled connection |
| `ConnectionStrings__Migrations` | Neon direct connection |
| `Cors__AllowedOrigins__0` | Exact HTTPS frontend origin, without `/` at the end |
| `ApiSettings__SigningKey` | Random secret of at least 32 bytes; Blueprint generates it |
| `PasswordReset__HashKey` | Separate random secret of at least 32 bytes; Blueprint generates it |
| `Gmail__SenderEmail` | Gmail sender address |
| `Gmail__ClientId` | OAuth client ID |
| `Gmail__ClientSecret` | OAuth client secret |
| `Gmail__RefreshToken` | Refresh token authorized for Gmail sending |
| `BootstrapAdmin__Email` | First cloud administrator's email |
| `BootstrapAdmin__Password` | First cloud administrator's password satisfying Identity requirements |
| `BootstrapAdmin__FullName` | Optional display name |

The bootstrap administrator is created active and email-confirmed **only if no administrator exists**. It does not reset passwords or promote an existing non-admin account. Remove the bootstrap password variable after the first successful sign-in. Use a new administrator email if it already belongs to another role in this database.

Email confirmation and password recovery use the existing Gmail HTTPS API, not SMTP. Configure the OAuth secrets on Render separately from local User Secrets. The frontend never receives these secrets.

Render sets `PORT`; the app listens on `0.0.0.0` at that port. HTTPS terminates at Render; forwarded headers are accepted only when Render's `RENDER=true` environment flag is present. The Docker runtime runs as the image's non-root application user. `/health/live` checks the process; `/health/ready` checks database reachability without exposing connection details.

## 3. Frontend Render static site

Repository: `Graduation-Project-BAU/Eyadty`, branch `main`. Use its root `render.yaml` Blueprint, or:

- Root directory: `eyadty-react`
- Build: `npm ci && npm run build`
- Publish directory: `dist`
- `VITE_API_BASE_URL=https://YOUR-BACKEND.onrender.com/api`
- Rewrite `/*` to `/index.html` (action: **Rewrite**, not Redirect).

Add the resulting frontend origin to the backend's `Cors__AllowedOrigins__0` and redeploy the backend. `VITE_API_BASE_URL` is compiled into the frontend; changing it requires rebuilding the static site. Render builds fail early if it is missing or points to localhost. Local Vite development keeps the original localhost fallback.

## 4. Local development stays available

Keep using the existing Visual Studio Development launch profile, local SQL Server connection, User Secrets, and `npm run dev`. Production configuration is not loaded by those profiles. Override `Database__Provider=SqlServer` explicitly if your shell has a different provider set.

For future migration changes, select the intended context explicitly:

```powershell
# Existing local SQL Server migrations:
dotnet ef migrations add MyChange --context ApplicationDbContext --output-dir Migrations
dotnet ef database update --context ApplicationDbContext

# PostgreSQL migrations (set its connection in environment variables first):
dotnet ef migrations add MyChangePostgres --context PostgresApplicationDbContext --output-dir Migrations/Postgres
dotnet ef database update --context PostgresApplicationDbContext
```

When changing the shared model, generate and validate migrations for both providers. Never apply the SQL Server migration history to Neon.

## 5. Validate the deployed environment

Verify both health endpoints, then cloud administrator login, patient registration and delivery of its confirmation email, email confirmation, patient login, doctor creation/confirmation, working hours, enabling doctor booking, booking/duplicate-booking protection, visit/prescription access, and account disable/session revocation. Newly created doctors start with booking disabled until an administrator enables it. Refresh a nested frontend route to confirm the SPA rewrite.

Local automated checks use an isolated PostgreSQL database. Cloud networking, actual Gmail delivery, Render startup, and Neon credentials must also be verified after the environment variables are supplied and deployment completes. Free hosting and suspended database computes can have cold-start delays; keep backend and database regions close together.

To reproduce local checks from this project directory:

```powershell
dotnet run --project Tests/RegressionChecks

# Read-only check of the existing local SQL Server connection and both migration models:
dotnet run --project Tests/RegressionChecks -- --providers

# Use a separate local PostgreSQL installation/cluster, never a database holding real records:
$env:EYADTY_TEST_POSTGRES='Host=127.0.0.1;Port=55432;Database=eyadty_deployment_test;Username=postgres;SSL Mode=Disable'
dotnet run --project Tests/RegressionChecks -- --postgres
```

The PostgreSQL integration checks reject cloud hosts and database names outside the `eyadty_deployment_test` prefix. They create synthetic records and capture outgoing emails in memory, including the confirmation/recovery codes. They do not test actual Gmail delivery or transfer local clinic data.
