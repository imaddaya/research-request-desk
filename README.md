# Research Request Desk

A local workspace for capturing research briefs, assigning analysts, and moving requests through review. PostgreSQL preserves each update and its activity entry together; version checks keep one session from silently overwriting another.

**C# · .NET 10 · ASP.NET Core · PostgreSQL · Npgsql · Angular · TypeScript · xUnit · Vitest · Playwright**

![The research request queue](docs/screenshots/queue.png)

## Run locally

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), Node.js 24 with npm, Git and PostgreSQL 18. Use two **dedicated** databases, `researchdesk` and `researchdesk_tests`, owned by your local database role. Do not point this demo at an existing business database. The application initializes its own three tables; it does not drop or reset them.

```powershell
git clone https://github.com/imaddaya/research-request-desk.git
cd research-request-desk
$env:ResearchDesk__ConnectionString = 'Host=localhost;Port=5432;Database=researchdesk;Username=your_role;Password=replace_locally'
$env:ResearchDesk__SeedDemo = 'true'
.\scripts\build.ps1
.\scripts\run.ps1
```

Open **http://127.0.0.1:5189**. Seeding adds eight clearly synthetic requests only when the request table is empty. All analyst names, briefs and notes in the captures are synthetic. Keep connection strings in your local environment; no credentials or database contents belong in Git.

On Linux/macOS, run the equivalent commands: `npm ci`, `npm test`, `npm run build` in `frontend/`; copy `frontend/dist/research-desk/browser/*` into `backend/wwwroot/`; set the same environment variables and run `dotnet run --project backend --urls http://127.0.0.1:5189`. For UI development, `npm start` serves port 5190 and proxies `/api` to port 5189.

## Use the desk

1. **Find a brief.** Search its title or subject, then combine status, priority and owner filters. The cards summarize the whole team; the table count describes the filtered view. Overdue dates use the UTC calendar consistently with the API.
2. **Create a request.** Choose **New request**, enter a title, subject, due date and useful research brief. Assign an analyst now or leave it unassigned.

![Create a research request](docs/screenshots/new-request.png)

3. **Assign and review.** Open a request title, choose an owner and select **Save changes**. Start review once an analyst is assigned. Complete the request when review is finished; completed details remain read-only until you reopen review.

![Request details, assignment and activity](docs/screenshots/request-details.png)

4. **Keep context.** Add notes before or after completion. Activity entries preserve creation, updates, status changes and notes. Reload the page to see the persisted records.
5. **Handle concurrent edits.** If another session changes the request, saving returns a conflict. Your draft remains visible until you explicitly choose **Reload latest record**. Review the current record before editing again.

[Watch the actual create → review → note recording](docs/screenshots/research-workflow.webm).

## Verify

The backend integration tests require a separate database whose name ends in `_tests`; the test host refuses other database names. Start the application on port 5189 for the browser tests. Browser tests create synthetic records in the running app's database.

```powershell
$env:RESEARCHDESK_TEST_CONNECTION = 'Host=localhost;Port=5432;Database=researchdesk_tests;Username=your_role;Password=replace_locally'
dotnet test backend.tests/ResearchDesk.Tests.csproj
cd frontend
npm test
npm run build
npx playwright install chromium
npx playwright test
```

The backend suite exercises PostgreSQL persistence, input rejection, assignment rules, review/completion/reopening, stale and concurrent writes, literal searches, and transaction rollback when an activity insert fails. Frontend unit tests cover form/date validation, filter encoding and API errors. Browser checks exercise the actual UI and API; see [verification and limitations](docs/VERIFICATION.md) for observed results. A manually triggered GitHub Actions workflow is supplied; local checks do not imply that workflow has run.

## Scope

This is a **loopback-only portfolio demonstration**, without authentication or per-user access controls. It is not a shared production research system, a market-data service or an investment recommendation tool. It demonstrates **modern .NET / ASP.NET Core**, not classic Windows-only .NET Framework 4.x. There are no paid APIs or external AI calls. Codex assisted implementation and debugging; source review, automated checks and rendered/browser inspection provide the verification evidence.

The [API contract](API-CONTRACT.md) documents request shapes and errors. `backend/schema.sql` defines storage and constraints; `backend/Store.cs` handles parameterized queries and transactions; `frontend/src/` contains the product interface.
