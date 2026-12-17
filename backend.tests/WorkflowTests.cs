using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using ResearchDesk;
using Xunit;

public sealed class TestApp : WebApplicationFactory<Program>
{
    public string Connection { get; } = Environment.GetEnvironmentVariable("RESEARCHDESK_TEST_CONNECTION") ?? throw new InvalidOperationException("Set RESEARCHDESK_TEST_CONNECTION to a dedicated PostgreSQL database ending in _tests.");
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        if (!(new NpgsqlConnectionStringBuilder(Connection).Database ?? "").EndsWith("_tests", StringComparison.Ordinal)) throw new InvalidOperationException("Only a dedicated _tests database is allowed.");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string,string?> { ["ResearchDesk:ConnectionString"] = Connection, ["ResearchDesk:SeedDemo"] = "false" }));
    }
}

public sealed class WorkflowTests(TestApp app) : IClassFixture<TestApp>
{
    readonly HttpClient client = app.CreateClient();
    static RequestInput Input(string? title = null, int? owner = 1) => new(title ?? "Coverage brief " + Guid.NewGuid().ToString("N")[..8], "Industrials", "Prepare a clearly sourced research discussion brief.", "Medium", owner, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2));
    async Task<RequestDetail> Create(RequestInput? body = null)
    {
        var response = await client.PostAsJsonAsync("/api/requests", body ?? Input());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RequestDetail>())!;
    }
    async Task<RequestDetail> Detail(long id) => (await client.GetFromJsonAsync<RequestDetail>($"/api/requests/{id}"))!;

    [Fact] public async Task HealthAndTeamComeFromPostgres()
    {
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);
        var analysts = await client.GetFromJsonAsync<Analyst[]>("/api/analysts");
        Assert.Equal(3, analysts!.Length); Assert.Contains(analysts, a => a.Name == "Maya Chen");
    }
    [Fact] public async Task CreatePersistsExactDetailsAndCreationActivity()
    {
        var input = Input("  Unique persisted brief  "); var detail = await Create(input);
        Assert.Equal("Unique persisted brief", detail.Request.Title); Assert.Equal("New", detail.Request.Status); Assert.Equal(1, detail.Request.Version);
        var saved = await Detail(detail.Request.Id);
        Assert.Equal(detail.Request, saved.Request); Assert.Single(saved.Activity); Assert.Equal("Created", saved.Activity[0].Kind);
    }
    [Theory] [InlineData("title")] [InlineData("subject")] [InlineData("description")] [InlineData("priority")] [InlineData("owner")] [InlineData("date")]
    public async Task InvalidInputNeverCreatesARequest(string field)
    {
        var input = Input();
        input = field switch { "title" => input with { Title = "x" }, "subject" => input with { Subject = " " }, "description" => input with { Description = "short" }, "priority" => input with { Priority = "Urgent" }, "owner" => input with { OwnerId = 99999 }, _ => input with { DueDate = null } };
        var response = await client.PostAsJsonAsync("/api/requests", input);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<Dictionary<string,string>>(); Assert.False(string.IsNullOrWhiteSpace(json!["message"]));
    }
    [Fact] public async Task NewRequestRequiresAssignmentBeforeReviewAndRejectsSkippedStates()
    {
        var detail = await Create(Input(owner: null)); var id = detail.Request.Id;
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/requests/{id}/transition", new TransitionInput(1, "Completed"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/requests/{id}/transition", new TransitionInput(1, "In review"))).StatusCode);
        Assert.Equal(1, (await Detail(id)).Request.Version);
    }
    [Fact] public async Task ReviewCompleteAndReopenPreserveHistoryAndPreventClosedEdits()
    {
        var detail = await Create(); var id = detail.Request.Id;
        foreach (var status in new[] { "In review", "Completed" })
        {
            var response = await client.PostAsJsonAsync($"/api/requests/{id}/transition", new TransitionInput(detail.Request.Version, status));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode); detail = (await response.Content.ReadFromJsonAsync<RequestDetail>())!; Assert.Equal(status, detail.Request.Status);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/requests/{id}", Input() with { Version = detail.Request.Version })).StatusCode);
        var reopened = await client.PostAsJsonAsync($"/api/requests/{id}/transition", new TransitionInput(detail.Request.Version, "In review"));
        Assert.Equal(HttpStatusCode.OK, reopened.StatusCode); var saved = await Detail(id); Assert.Equal("In review", saved.Request.Status); Assert.Equal(4, saved.Activity.Count);
    }
    [Fact] public async Task UpdateChangesAssignmentAndDeadlineAndRejectsStaleVersion()
    {
        var detail = await Create(); var id = detail.Request.Id;
        var input = Input("Updated coverage brief", 2) with { Version = 1, Priority = "High", DueDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(4) };
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/requests/{id}", input)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/requests/{id}", input with { Title = "Stale overwritten title" })).StatusCode);
        var saved = await Detail(id); Assert.Equal(input.Title, saved.Request.Title); Assert.Equal("Omar Haddad", saved.Request.OwnerName); Assert.Equal(input.DueDate, saved.Request.DueDate); Assert.Equal(2, saved.Activity.Count);
    }
    [Fact] public async Task ConcurrentSavesAcceptExactlyOneVersion()
    {
        var detail = await Create(); var id = detail.Request.Id;
        var responses = await Task.WhenAll(client.PutAsJsonAsync($"/api/requests/{id}", Input("First concurrent brief") with { Version = 1 }), client.PutAsJsonAsync($"/api/requests/{id}", Input("Second concurrent brief") with { Version = 1 }));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK); Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var saved = await Detail(id); Assert.Equal(2, saved.Request.Version); Assert.Equal(2, saved.Activity.Count);
    }
    [Fact] public async Task NotesIncrementVersionAndTreatMarkupAsData()
    {
        var detail = await Create(); var id = detail.Request.Id; const string body = "<script>alert('example')</script> & source review";
        var response = await client.PostAsJsonAsync($"/api/requests/{id}/notes", new NoteInput(1, body));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); var saved = await Detail(id); Assert.Equal(2, saved.Request.Version); Assert.Equal(body, saved.Activity[0].Message);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/requests/{id}/notes", new NoteInput(1, "Stale note"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/requests/{id}/notes", new NoteInput(2, " "))).StatusCode);
        Assert.Equal(2, (await Detail(id)).Activity.Count);
    }
    [Fact] public async Task SearchAndCombinedFiltersAreLiteralAndSummaryStaysGlobal()
    {
        var token = Guid.NewGuid().ToString("N")[..8]; var title = $"Literal %_ {token} brief";
        await Create(Input(title, null) with { Priority = "High" });
        var result = await client.GetFromJsonAsync<RequestList>("/api/requests?search=" + Uri.EscapeDataString($"%_ {token}") + "&priority=High&status=New&ownerId=unassigned");
        Assert.Single(result!.Items); Assert.Equal(title, result.Items[0].Title); Assert.True(result.Summary.Open >= 1);
        Assert.Empty((await client.GetFromJsonAsync<RequestList>("/api/requests?search=nosuchrecord" + token))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/requests?status=Unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/requests?ownerId=oops")).StatusCode);
    }
    [Fact] public async Task FailedActivityInsertRollsBackVersionAndNote()
    {
        var detail = await Create(); var id = detail.Request.Id;
        await using var connection = new NpgsqlConnection(app.Connection); await connection.OpenAsync();
        await using (var cmd = new NpgsqlCommand("CREATE OR REPLACE FUNCTION fail_demo_note() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF NEW.message='force rollback test' THEN RAISE EXCEPTION 'injected failure'; END IF; RETURN NEW; END $$; CREATE TRIGGER fail_demo_note BEFORE INSERT ON activity FOR EACH ROW EXECUTE FUNCTION fail_demo_note();", connection)) await cmd.ExecuteNonQueryAsync();
        try
        {
            var response = await client.PostAsJsonAsync($"/api/requests/{id}/notes", new NoteInput(1, "force rollback test"));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var saved = await Detail(id); Assert.Equal(1, saved.Request.Version); Assert.Single(saved.Activity);
        }
        finally { await using var cmd = new NpgsqlCommand("DROP TRIGGER IF EXISTS fail_demo_note ON activity; DROP FUNCTION IF EXISTS fail_demo_note();", connection); await cmd.ExecuteNonQueryAsync(); }
    }
    [Fact] public async Task MissingIdsAndMalformedJsonHaveUsefulResponses()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/requests/9223372036854775807")).StatusCode);
        var response = await client.PostAsync("/api/requests", new StringContent("{bad", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); Assert.Contains("message", await response.Content.ReadAsStringAsync());
    }
}
