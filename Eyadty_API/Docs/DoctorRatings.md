# Verified-visit star ratings

Patients rate completed visits from one to five stars in My Visits. Each visit has one rating; saving again updates that rating without increasing the count. Incomplete visits and visits owned by another account cannot be rated. There are no public comments or patient identities in rating responses.

The public doctor directory, individual doctor page, and administrator doctor list show the same arithmetic mean and rating count. Empty histories show no ratings rather than a zero-star quality score. Ratings describe patient experience, not a clinical-quality guarantee. Administrators can read aggregate results but cannot change patient ratings.

API: `GET /api/ratings/doctors` returns public aggregates; `GET /api/ratings/me` returns the current patient's ratings; `PUT /api/ratings/visits/{visitId}` accepts `{ "stars": 1..5 }` from patients only. A visit primary key prevents duplicate ratings, a database check bounds stars, and the backend verifies visit ownership and completion on every write. Concurrent initial submissions may return 409 and can be retried after refresh.

Apply the matching migration before using ratings: `dotnet ef database update --context ApplicationDbContext` for SQL Server, or `dotnet ef database update --context PostgresApplicationDbContext` with PostgreSQL design-time connection configuration. Render's existing PostgreSQL migration-on-startup setting can apply its migration when enabled. Do not apply both provider histories to one database.

Verification: `dotnet run --project Tests/RegressionChecks -- --ratings` creates and removes a uniquely named disposable SQL Server database, verifies ownership/completion, edits without duplicates, aggregate privacy, and star bounds. Frontend `npm test`, lint and build cover API payloads and existing workflows. No application database is changed by these checks.
