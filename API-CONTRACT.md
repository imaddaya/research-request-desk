# Local application contract

All routes are same-origin under `/api`. Dates are ISO dates and IDs are integers. This is a loopback-only demonstration with synthetic requests, with no login or external data service.

- `GET /api/health` → `{status:"ok"}` (503 when PostgreSQL is unavailable).
- `GET /api/analysts` → `[{id:1,name:"Maya Chen",initials:"MC"}, ...]`.
- `GET /api/requests?search=&status=&priority=&ownerId=` → `{items:[Request],summary:{open:6,inReview:2,completed:3,overdue:1}}`. Blank filters mean all; status is `New`, `In review`, `Completed`; priority is `High`, `Medium`, `Low`; ownerId is an analyst ID or `unassigned`. Summary is across all requests, independent of filters. Search matches title and subject.
- `GET /api/requests/{id}` → `{request:Request,activity:[{id,kind,message,createdAt}]}`.
- `POST /api/requests` body `{title,subject,description,priority,ownerId,dueDate}` → 201 `{request:Request,activity:[...]}`. ownerId can be null; dueDate is required `YYYY-MM-DD`. Title 5–120 chars, subject 2–60, description 10–2000, priority must be in the list, ownerId must exist. New status always `New`.
- `PUT /api/requests/{id}` body `{version,title,subject,description,priority,ownerId,dueDate}` → same detail shape. Positive version required; completed requests cannot be edited (409).
- `POST /api/requests/{id}/transition` body `{version,status}` → same detail shape. Allowed: `New`→`In review`, `In review`→`Completed`, `Completed`→`In review`. Other transitions return 409. Unassigned requests cannot enter review or complete (409).
- `POST /api/requests/{id}/notes` body `{version,body}` → same detail shape. Body 1–2000 chars. Notes increase the request version, including on completed records.

`Request` fields: `{id,title,subject,description,priority,status,ownerId,ownerName,dueDate,version,createdAt,updatedAt}`. Unassigned ownerName is `Unassigned`. Seed analysts: Maya Chen (MC), Omar Haddad (OH), Lina Brooks (LB). All names and requests are synthetic.

Errors are `{message:"Actionable explanation"}`. Validation 400, unknown ID 404, conflicting or stale version 409, unavailable DB 503. A stale save must not overwrite another update; UI preserves the draft until the user explicitly reloads the latest record. Business mutations and their activity entries are atomic. No fake controls or unimplemented navigation.
