using System.Data;
using Npgsql;
using NpgsqlTypes;

namespace ResearchDesk;

public sealed class Store : IAsyncDisposable
{
    readonly NpgsqlDataSource data;
    readonly IConfiguration config;
    const string Columns = "r.id,r.title,r.subject,r.description,r.priority,r.status,r.owner_id,coalesce(a.name,'Unassigned'),r.due_date,r.version,r.created_at,r.updated_at";
    public Store(IConfiguration configuration)
    {
        config = configuration;
        var connection = config["ResearchDesk:ConnectionString"] ?? throw new InvalidOperationException("Set ResearchDesk__ConnectionString to a dedicated local PostgreSQL database.");
        data = NpgsqlDataSource.Create(connection);
    }
    static NpgsqlCommand Cmd(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, params (string, object?)[] values)
    {
        var cmd = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in values)
        {
            if (value is null) cmd.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Integer) { Value = DBNull.Value });
            else cmd.Parameters.AddWithValue(name, value);
        }
        return cmd;
    }
    static RequestItem Item(NpgsqlDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetInt32(6), r.GetString(7), r.GetFieldValue<DateOnly>(8), r.GetInt64(9), r.GetFieldValue<DateTimeOffset>(10), r.GetFieldValue<DateTimeOffset>(11));
    static async Task<RequestItem> Read(NpgsqlConnection c, NpgsqlTransaction tx, long id, bool locked, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, $"SELECT {Columns} FROM requests r LEFT JOIN analysts a ON a.id=r.owner_id WHERE r.id=@id" + (locked ? " FOR UPDATE OF r" : ""), ("id", id));
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new RequestError(404, "Request not found.");
        return Item(reader);
    }
    static async Task Log(NpgsqlConnection c, NpgsqlTransaction tx, long id, string kind, string message, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, "INSERT INTO activity(request_id,kind,message) VALUES(@id,@kind,@message)", ("id", id), ("kind", kind), ("message", message));
        await cmd.ExecuteNonQueryAsync(ct);
    }
    static async Task Owner(NpgsqlConnection c, NpgsqlTransaction tx, int? ownerId, CancellationToken ct)
    {
        if (ownerId is null) return;
        await using var cmd = Cmd(c, tx, "SELECT EXISTS(SELECT 1 FROM analysts WHERE id=@id)", ("id", ownerId.Value));
        if (!(bool)(await cmd.ExecuteScalarAsync(ct))!) throw new RequestError(400, "Choose an analyst from the team list.");
    }
    public async Task InitializeAsync()
    {
        await using var c = await data.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        await using (var schema = Cmd(c, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql")))) await schema.ExecuteNonQueryAsync();
        await using var guard = Cmd(c, tx, "SELECT pg_advisory_xact_lock(51905189); SELECT count(*) FROM requests");
        long count;
        await using (var reader = await guard.ExecuteReaderAsync())
        {
            await reader.NextResultAsync(); await reader.ReadAsync(); count = reader.GetInt64(0);
        }
        if (config.GetValue<bool>("ResearchDesk:SeedDemo") && count == 0)
        {
            (string title, string subject, string text, string priority, string status, int? owner, int days)[] examples = [
                ("Regional banks: quarterly earnings", "Banking", "Compare reported earnings drivers and prepare a concise briefing for the team review.", "High", "In review", 1, 2),
                ("Consumer staples: margin watch", "Consumer", "Summarize the latest public margin trends and flag the questions that need follow-up.", "Medium", "New", 2, 4),
                ("Energy transition: source check", "Energy", "Review the cited public sources and record which assumptions still need validation.", "High", "New", null, 1),
                ("Telecom outlook: discussion brief", "Telecom", "Prepare a short discussion brief covering operating trends, sources and open questions.", "Medium", "In review", 3, -1),
                ("Logistics coverage: reading pack", "Industrials", "Collect the public source reading list for the next coverage planning discussion.", "Low", "New", 2, 6),
                ("Healthcare themes: review notes", "Healthcare", "Consolidate the review notes and identify the next research questions for the team.", "Medium", "Completed", 1, -3),
                ("Weekly market context", "Cross-sector", "Prepare the weekly context note using clearly labeled public reference material.", "Low", "Completed", 3, -2),
                ("Retail sector: briefing update", "Consumer", "Update the internal briefing structure and clarify the outstanding source requests.", "High", "New", null, 3)
            ];
            foreach (var e in examples)
            {
                await using var insert = Cmd(c, tx, "INSERT INTO requests(title,subject,description,priority,status,owner_id,due_date) VALUES(@title,@subject,@text,@priority,@status,@owner,@due) RETURNING id", ("title", e.title), ("subject", e.subject), ("text", e.text), ("priority", e.priority), ("status", e.status), ("owner", e.owner), ("due", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(e.days)));
                var id = (long)(await insert.ExecuteScalarAsync())!;
                await Log(c, tx, id, "Created", "Synthetic example request added to the team queue.", default);
            }
        }
        await tx.CommitAsync();
    }
    public async Task Ping(CancellationToken ct) { await using var cmd = data.CreateCommand("SELECT 1"); await cmd.ExecuteScalarAsync(ct); }
    public async Task<IReadOnlyList<Analyst>> Analysts(CancellationToken ct)
    {
        var list = new List<Analyst>();
        await using var cmd = data.CreateCommand("SELECT id,name,initials FROM analysts ORDER BY id");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new(r.GetInt32(0), r.GetString(1), r.GetString(2)));
        return list;
    }
    public async Task<RequestList> List(string? search, string? status, string? priority, string? ownerId, CancellationToken ct)
    {
        search = search?.Trim() ?? ""; status ??= ""; priority ??= ""; ownerId ??= "";
        if (search.Length > 160 || (status != "" && !Rules.Statuses.Contains(status)) || (priority != "" && !Rules.Priorities.Contains(priority))) throw new RequestError(400, "Use a valid status, priority and search of at most 160 characters.");
        int owner = 0;
        if (ownerId != "" && ownerId != "unassigned" && (!int.TryParse(ownerId, out owner) || owner <= 0)) throw new RequestError(400, "Choose a valid analyst filter.");
        await using var c = await data.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var clauses = new List<string>(); var values = new List<(string, object?)>();
        if (search != "") { clauses.Add("(r.title ILIKE @search ESCAPE '\\' OR r.subject ILIKE @search ESCAPE '\\')"); values.Add(("search", "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%")); }
        if (status != "") { clauses.Add("r.status=@status"); values.Add(("status", status)); }
        if (priority != "") { clauses.Add("r.priority=@priority"); values.Add(("priority", priority)); }
        if (ownerId == "unassigned") clauses.Add("r.owner_id IS NULL");
        else if (ownerId != "") { clauses.Add("r.owner_id=@owner"); values.Add(("owner", owner)); }
        var items = new List<RequestItem>();
        await using (var cmd = Cmd(c, tx, $"SELECT {Columns} FROM requests r LEFT JOIN analysts a ON a.id=r.owner_id" + (clauses.Count == 0 ? "" : " WHERE " + string.Join(" AND ", clauses)) + " ORDER BY CASE r.status WHEN 'New' THEN 0 WHEN 'In review' THEN 1 ELSE 2 END,r.due_date,r.id", values.ToArray()))
        await using (var reader = await cmd.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) items.Add(Item(reader));
        Summary summary;
        await using (var cmd = Cmd(c, tx, "SELECT count(*) FILTER(WHERE status<>'Completed'),count(*) FILTER(WHERE status='In review'),count(*) FILTER(WHERE status='Completed'),count(*) FILTER(WHERE status<>'Completed' AND due_date<@today) FROM requests", ("today", DateOnly.FromDateTime(DateTime.UtcNow))))
        await using (var reader = await cmd.ExecuteReaderAsync(ct)) { await reader.ReadAsync(ct); summary = new(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3)); }
        await tx.CommitAsync(ct);
        return new(items, summary);
    }
    public async Task<RequestDetail> Detail(long id, CancellationToken ct)
    {
        await using var c = await data.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var item = await Read(c, tx, id, false, ct); var activity = new List<Activity>();
        await using (var cmd = Cmd(c, tx, "SELECT id,kind,message,created_at FROM activity WHERE request_id=@id ORDER BY id DESC", ("id", id)))
        await using (var reader = await cmd.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) activity.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3)));
        await tx.CommitAsync(ct);
        return new(item, activity);
    }
    public async Task<RequestDetail> Create(RequestInput raw, CancellationToken ct)
    {
        var input = Rules.Validate(raw);
        await using var c = await data.OpenConnectionAsync(ct); await using var tx = await c.BeginTransactionAsync(ct);
        await Owner(c, tx, input.OwnerId, ct);
        await using var cmd = Cmd(c, tx, "INSERT INTO requests(title,subject,description,priority,owner_id,due_date) VALUES(@title,@subject,@description,@priority,@owner,@due) RETURNING id", Fields(input));
        var id = (long)(await cmd.ExecuteScalarAsync(ct))!;
        await Log(c, tx, id, "Created", "Request created and added to the team queue.", ct);
        await tx.CommitAsync(ct); return await Detail(id, ct);
    }
    static (string, object?)[] Fields(RequestInput input) => [("title", input.Title), ("subject", input.Subject), ("description", input.Description), ("priority", input.Priority), ("owner", input.OwnerId), ("due", input.DueDate!.Value)];
    public async Task<RequestDetail> Update(long id, RequestInput raw, CancellationToken ct)
    {
        var input = Rules.Validate(raw);
        await using var c = await data.OpenConnectionAsync(ct); await using var tx = await c.BeginTransactionAsync(ct);
        var current = await Read(c, tx, id, true, ct); Rules.Version(input.Version, current);
        if (current.Status == "Completed") throw new RequestError(409, "Reopen this completed request before editing its details.");
        if (current.Status == "In review" && input.OwnerId is null) throw new RequestError(409, "An in-review request must keep an assigned analyst.");
        await Owner(c, tx, input.OwnerId, ct);
        await using var cmd = Cmd(c, tx, "UPDATE requests SET title=@title,subject=@subject,description=@description,priority=@priority,owner_id=@owner,due_date=@due,version=version+1,updated_at=now() WHERE id=@id AND version=@version", [..Fields(input), ("id", id), ("version", input.Version)]);
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) throw new RequestError(409, "Request changed. Reload before saving.");
        await Log(c, tx, id, "Updated", "Request details, assignment or deadline updated.", ct);
        await tx.CommitAsync(ct); return await Detail(id, ct);
    }
    public async Task<RequestDetail> Transition(long id, TransitionInput input, CancellationToken ct)
    {
        await using var c = await data.OpenConnectionAsync(ct); await using var tx = await c.BeginTransactionAsync(ct);
        var current = await Read(c, tx, id, true, ct); Rules.Version(input.Version, current); Rules.Transition(current, input.Status);
        await using var cmd = Cmd(c, tx, "UPDATE requests SET status=@status,version=version+1,updated_at=now() WHERE id=@id AND version=@version", ("status", input.Status!), ("id", id), ("version", input.Version));
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) throw new RequestError(409, "Request changed. Reload before saving.");
        await Log(c, tx, id, "Status changed", $"{current.Status} → {input.Status}.", ct);
        await tx.CommitAsync(ct); return await Detail(id, ct);
    }
    public async Task<RequestDetail> Note(long id, NoteInput input, CancellationToken ct)
    {
        var body = Rules.Text(input.Body, 1, 2000, "Note");
        await using var c = await data.OpenConnectionAsync(ct); await using var tx = await c.BeginTransactionAsync(ct);
        var current = await Read(c, tx, id, true, ct); Rules.Version(input.Version, current);
        await using var cmd = Cmd(c, tx, "UPDATE requests SET version=version+1,updated_at=now() WHERE id=@id AND version=@version", ("id", id), ("version", input.Version));
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) throw new RequestError(409, "Request changed. Reload before saving.");
        await Log(c, tx, id, "Note", body, ct);
        await tx.CommitAsync(ct); return await Detail(id, ct);
    }
    public ValueTask DisposeAsync() => data.DisposeAsync();
}
