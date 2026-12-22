# Clinic mapping plan and implementation

## User benefit

Help a patient locate the clinic and plan the journey before an appointment. The public `/location` page is reachable from navigation, the home visit section, and appointment cards. It also works before sign-in.

1. Show the hospital destination and a readable address.
2. Request the device location only after an explicit button press.
3. Show both points, device accuracy, and approximate direct distance.
4. Open actual driving or walking directions in Google Maps. Without location permission, Google Maps lets the user choose an origin.
5. Support Arabic/English, permission failures, unavailable location, timeouts, map-image failures, and clearing the temporary position.

## Destination and architecture

`GET /api/clinic/location` returns public names, addresses, coordinates, and a demonstration flag. The default destination is the approximate Jordan University Hospital site at **32.00690, 35.87449**, not a verified entrance. The UI explicitly identifies this as a student-project example with no hospital affiliation. Verify the actual entrance before any real clinical deployment.

Backend `ClinicLocationOptions` is bound and validated at startup. Override its properties through `ClinicLocation__*` environment variables, including names/addresses in both languages, latitude, longitude, and `IsDemonstration`. No database migration is necessary; the application represents one clinic location, not a directory of independently located hospitals.

The frontend uses lazily loaded Leaflet 1.9.4 and HTTPS OpenStreetMap tiles with visible attribution. Alternative tile URL and attribution are trusted build-time settings. Google Maps URLs require no API key. Public map tiles have a best-effort service policy, not guaranteed availability; external directions remain usable if images fail.

The dashed connection is explicitly **direct distance**, not a computed road route. Haversine distance does not claim to estimate driving distance, travel time, or traffic. Google Maps provides those estimates when opened. This avoids a paid routing dependency or reliance on a public routing demo server.

## Location handling and deployment

The browser uses a one-time location request with a 15-second timeout, not continuous tracking. Position stays only in page memory. Late callbacks are ignored after clearing, retrying, or unmounting. No patient coordinates are submitted to the backend or database. The map provider receives requests for the displayed area; the external directions link includes the origin only when the user has requested it. The UI explains these choices before location access.

Use HTTPS on Render; localhost is supported for development. If deploying additional Permissions-Policy or CSP headers, allow same-origin geolocation and the configured tile images. Preserve normal browser referrers for OpenStreetMap. Keep the frontend SPA rewrite for direct `/location` navigation. No Google key, paid API, or new account is required by this implementation.

## Verification

- `dotnet run --project Tests/RegressionChecks -- --location`: real anonymous HTTP contract, default destination, configuration override and coordinate validation; no live database or email.
- Frontend `npm test`: coordinate bounds, Haversine behavior, safe directions URLs with/without origin, location errors, public API contract, and existing regression checks.
- Frontend lint and production build.
- Browser scenarios: load map/attribution; permission grant/denial/timeout; clear during request; retry; walking/car; external directions with/without origin; return after navigation; Arabic RTL/dark theme/mobile; blocked map images. Report any browser automation limitation separately from automated checks.

## References

- [OpenStreetMap hospital feature](https://www.openstreetmap.org/way/744873441)
- [Google Maps URLs](https://developers.google.com/maps/documentation/urls/get-started)
- [OpenStreetMap tile usage policy](https://operations.osmfoundation.org/policies/tiles/)
- [Browser geolocation](https://developer.mozilla.org/en-US/docs/Web/API/Geolocation/getCurrentPosition)
