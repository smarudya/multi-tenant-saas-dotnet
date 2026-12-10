using TenantSaas.Api.Middleware;
using TenantSaas.Api.Tenancy;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddSingleton<ITenantRegistry, InMemoryTenantRegistry>();
builder.Services.AddSingleton<IProjectStore, InMemoryProjectStore>();
builder.Services.AddTenantRateLimiting();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseApiSecurityHeaders();
app.UseExceptionHandler();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseRateLimiter();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

var api = app.MapGroup("/api");

api.MapGet("/projects", (HttpContext ctx, IProjectStore store) =>
    Results.Ok(store.List(ctx.GetTenant().TenantId)));

api.MapGet("/projects/{id:guid}", (Guid id, HttpContext ctx, IProjectStore store) =>
    store.Get(ctx.GetTenant().TenantId, id) is { } p ? Results.Ok(p) : Results.NotFound());

api.MapPost("/projects", (CreateProject body, HttpContext ctx, IProjectStore store, ITenantRegistry registry) =>
{
    if (string.IsNullOrWhiteSpace(body.Name) || body.Name.Length > 100)
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "Name is required (max 100 chars).");

    var tenantId = ctx.GetTenant().TenantId;
    var created = store.Add(tenantId, body.Name.Trim(), registry.Get(tenantId).Plan.MaxProjects);
    return created is null
        ? Results.Problem(statusCode: StatusCodes.Status402PaymentRequired, detail: "Plan project limit reached.")
        : Results.Created($"/api/projects/{created.Id}", created);
});

api.MapDelete("/projects/{id:guid}", (Guid id, HttpContext ctx, IProjectStore store) =>
    store.Delete(ctx.GetTenant().TenantId, id) ? Results.NoContent() : Results.NotFound());

// Stub: returns the plan from the static registry. No billing provider integration.
api.MapGet("/subscription", (HttpContext ctx, IProjectStore store, ITenantRegistry registry) =>
{
    var tenantId = ctx.GetTenant().TenantId;
    var t = registry.Get(tenantId);
    return Results.Ok(new
    {
        tenant = t.Id,
        plan = t.Plan,
        usage = new { projects = store.List(tenantId).Count },
        stub = true
    });
});

app.Run();

public sealed record CreateProject(string? Name);

public partial class Program;
