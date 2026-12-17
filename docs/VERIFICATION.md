# Verification

Checks are against the repository source and a dedicated local PostgreSQL 18 cluster, with no live market-data or AI service. The runtime is .NET 10 and Node.js 24 on Windows.

Observed checks on 17 December 2026:

- Backend Release build: passed, zero warnings and errors.
- xUnit real PostgreSQL integration suite: 16 passed, zero failures/skips.
- Frontend Vitest suite: 16 passed.
- Angular production build: passed.
- Chromium browser checks: 3 passed (complete workflow and persistence, stale-draft/reload, mobile filters and empty/network-error/retry states).
- Actual queue, detail and creation screenshots reviewed; the short WebM records real create → review → note interaction.
- Production HTML, API and static assets served together on localhost:5189; due-date regression asserts the exact calendar date.

The integration suite verifies the actual ASP.NET Core application through `WebApplicationFactory`, rather than replacing PostgreSQL with an in-memory database. The simultaneous-save test accepts one update and rejects the other as stale. A test-only PostgreSQL trigger forces an activity insert to fail and verifies that both the version change and note roll back. That trigger runs only in the dedicated `_tests` database and is removed in `finally`.

Browser review identified and corrected missing precise accessible names on owner selectors, and a date-only display that shifted a deadline when formatted as UTC from a local midnight. Due dates now use an explicit UTC instant for display, with an exact-date browser regression assertion. Production CSS no longer depends on an inline script, so the page can retain its restrictive script policy.

The Windows browser helper could not operate because URL policy enforcement was unavailable for its Firefox window. It was stopped. Separate headless Chromium tests and captures inspect this local application only. No employer form was filled or submitted.

No multi-user authentication, authorization, production deployment, migration upgrade, load, external penetration or accessibility certification is claimed. Manual CI workflow availability is separate from execution.
