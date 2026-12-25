# Appointment star ratings

Patients rate non-cancelled bookings after their end time, or visits explicitly completed by a doctor, from one to five stars. Each appointment has one rating; editing it never increases the count. Future incomplete bookings, cancelled bookings and bookings owned by another patient cannot be rated. There are no public comments or patient identities in rating responses.

The public doctor directory, individual doctor page, and administrator doctor list show the same arithmetic mean and rating count. Empty histories show no ratings rather than a zero-star quality score. Ratings describe patient experience, not a clinical-quality guarantee. Administrators can read aggregate results but cannot change patient ratings.

For the educational demo, `Ratings:EnableDemoRatings` is enabled in appsettings.json. An unrated doctor then receives a stable presentation-only sample between 3.5 and 4.9, with `isDemo: true` and `count: 0`. The UI labels it as a demo with no patient ratings. No visits, appointments, or synthetic ratings are inserted. Once any real rating exists, the summary uses only real patient ratings and sets `isDemo: false`; the sample is never included in the average. Booking alone does not change a rating. Disable all samples with `Ratings__EnableDemoRatings=false`. No additional migration is required for this fallback; the original ratings table must still exist.

API: `GET /api/ratings/doctors` returns public aggregates; `GET /api/ratings/me` returns the current patient's ratings; `PUT /api/ratings/appointments/{appointmentId}` accepts `{ "stars": 1..5 }` from patients only. The legacy visit endpoint resolves the same appointment rating. An appointment primary key prevents duplicate ratings, a database check bounds stars, and the backend verifies ownership, cancellation and end time or clinical completion on every write. Concurrent initial submissions may return 409 and can be retried after refresh.

Apply the matching migration before using ratings: `dotnet ef database update --context ApplicationDbContext` for SQL Server, or `dotnet ef database update --context PostgresApplicationDbContext` with PostgreSQL design-time connection configuration. Render's existing PostgreSQL migration-on-startup setting can apply its migration when enabled. Do not apply both provider histories to one database.

Verification: `dotnet run --project Tests/RegressionChecks -- --ratings` creates and removes a uniquely named disposable SQL Server database, verifies ownership/completion, edits without duplicates, aggregate privacy, and star bounds. Frontend `npm test`, lint and build cover API payloads and existing workflows. No application database is changed by these checks.


## Appointment expiry correction

A past uncompleted booking no longer blocks a new booking with the same doctor. Only non-cancelled, uncompleted bookings whose EndsAt is still in the future block another booking. Expired Booked records display Ended; completed and in-progress clinical records retain their distinct visit status. Expiry never creates or completes a medical visit.

Patient pages poll owner-scoped pending rating invitations every thirty seconds while focused and refresh on returning to the site. Invitations are in-app only, not emails or push messages. Dismissing an invitation is temporary; saving a rating removes it from pending results. Patient appointment lists refresh every thirty seconds and update elapsed Booked labels from the current clock.

The SQL Server and PostgreSQL AddAppointmentRatings migrations create AppointmentRatings keyed by AppointmentId and copy all existing DoctorRatings through their visit-to-appointment relation. The old DoctorRatings table is retained as a historical archive; all current reads and writes use AppointmentRatings exclusively, preventing duplicate counting. Legacy PUT /ratings/visits/{id} remains compatible and resolves the visit's booking. New endpoints: GET /ratings/pending and PUT /ratings/appointments/{id}. Apply the matching migration before using the updated backend. Render's configured PostgreSQL startup migration handles it on deployment when enabled.

Run `dotnet run --project Tests/RegressionChecks -- --expired-appointments` for isolated SQLite tests using a UTC timestamp adapter. Checks cover previous-day expiry, exact end-time boundary, future rebooking blocks, migrated ratings, owner-only eligibility, cancellation rejection, editing, pending invitation removal and absence of fabricated visits. Existing SQL/PG booking locks and overlap protections remain in force.
