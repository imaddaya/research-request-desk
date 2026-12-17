using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using ResearchDesk;

var builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrWhiteSpace(builder.Configuration["urls"])) builder.WebHost.UseUrls("http://127.0.0.1:5189");
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16_384);
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddSingleton<Store>();
var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'";
    if (context.Request.Path.StartsWithSegments("/api")) context.Response.Headers.CacheControl = "no-store";
    try { await next(context); }
    catch (RequestError error) { context.Response.StatusCode = error.Status; await context.Response.WriteAsJsonAsync(new { error.Message }); }
    catch (BadHttpRequestException) { context.Response.StatusCode = 400; await context.Response.WriteAsJsonAsync(new { message = "Send valid JSON with the required fields and an ISO due date." }); }
    catch (NpgsqlException error)
    {
        app.Logger.LogWarning("Database request failed ({ErrorType})", error.GetType().Name);
        context.Response.StatusCode = 503;
        await context.Response.WriteAsJsonAsync(new { message = "The database is unavailable. Check PostgreSQL and try again." });
    }
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/", () => Results.File(Path.Combine(app.Environment.ContentRootPath, "wwwroot", "index.html"), "text/html"));
var store = app.Services.GetRequiredService<Store>();
await store.InitializeAsync();
app.MapGet("/api/health", async (Store db, CancellationToken ct) => { await db.Ping(ct); return Results.Ok(new { status = "ok" }); });
app.MapGet("/api/analysts", async (Store db, CancellationToken ct) => Results.Ok(await db.Analysts(ct)));
app.MapGet("/api/requests", async (string? search, string? status, string? priority, string? ownerId, Store db, CancellationToken ct) =>
    Results.Ok(await db.List(search, status, priority, ownerId, ct)));
app.MapGet("/api/requests/{id:long}", async (long id, Store db, CancellationToken ct) => Results.Ok(await db.Detail(id, ct)));
app.MapPost("/api/requests", async (RequestInput input, Store db, CancellationToken ct) =>
{
    var result = await db.Create(input, ct);
    return Results.Created($"/api/requests/{result.Request.Id}", result);
});
app.MapPut("/api/requests/{id:long}", async (long id, RequestInput input, Store db, CancellationToken ct) => Results.Ok(await db.Update(id, input, ct)));
app.MapPost("/api/requests/{id:long}/transition", async (long id, TransitionInput input, Store db, CancellationToken ct) => Results.Ok(await db.Transition(id, input, ct)));
app.MapPost("/api/requests/{id:long}/notes", async (long id, NoteInput input, Store db, CancellationToken ct) => Results.Ok(await db.Note(id, input, ct)));
app.MapFallback(async context =>
{
    context.Response.StatusCode = 404;
    await context.Response.WriteAsJsonAsync(new { message = "This page or API endpoint does not exist." });
});
app.Run();

public partial class Program { }
