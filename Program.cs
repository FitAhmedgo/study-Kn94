using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;

if (args.Contains("install-browser")) return Microsoft.Playwright.Program.Main(["install", "chromium"]);

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets(typeof(Program).Assembly, optional: true);
builder.Logging.ClearProviders(); // مفيش لوجز خالص، فمفيش محتوى يتسرب
builder.WebHost.UseUrls("http://127.0.0.1:3000");
const long MB = 1024 * 1024;
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 41 * MB);
builder.Services.Configure<FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = 41 * MB;
    o.MemoryBufferThreshold = int.MaxValue; // الملفات تفضل في الذاكرة ومتتكتبش على القرص
});

var key = builder.Configuration["ANTHROPIC_API_KEY"];
var model = builder.Configuration["ANTHROPIC_MODEL"] ?? "claude-sonnet-5-6";
var origin = builder.Configuration["APP_ORIGIN"] ?? "http://localhost:3000";
if (string.IsNullOrWhiteSpace(key)) { Console.WriteLine("ANTHROPIC_API_KEY مش متظبط."); return 1; }

var app = builder.Build();
app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor }); // بيثق في البروكسي المحلي بس
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'";
    h.XContentTypeOptions = "nosniff";
    h.StrictTransportSecurity = "max-age=31536000";
    h.AccessControlAllowOrigin = origin;
    if (ctx.Request.Path.StartsWithSegments("/api")) h.CacheControl = "no-store";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();

var jobs = new ConcurrentDictionary<string, Job>();
var limiter = new Limiter();
var ai = new Summarizer(key, model);
var running = 0;

app.MapPost("/api/jobs", async (HttpRequest req) =>
{
    static IResult No(string error, int status = 400) => Results.Json(new { error }, statusCode: status);
    if (req.Headers.Origin != origin) return No("طلب غير مسموح.", 403);
    if (req.ContentLength is null or > 41 * MB) return No("إجمالي الملفات لازم يبقى أقل من 40 ميجا.", 413);
    if (!limiter.Allow(req.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "")) return No("وصلت للحد الأقصى للطلبات. جرّب بعدين.", 429);
    if (Interlocked.Increment(ref running) > 2) { Interlocked.Decrement(ref running); return No("السيرفر مشغول، جرّب بعد دقايق.", 503); }

    var started = false;
    try
    {
        if (!req.HasFormContentType) return No("طلب غير صالح.");
        var form = await req.ReadFormAsync();
        var course = form["course"].ToString().Trim();
        if (course.Length is 0 or > 120) return No("اكتب اسم المادة والكورس.");
        if (form.Files.Count is 0 or > 5) return No("ارفع من ملف لخمس ملفات.");
        var buffers = new List<byte[]>();
        foreach (var f in form.Files)
        {
            if (f.Length > 20 * MB || f.ContentType != "application/pdf") return No("كل ملف لازم يكون PDF وأقل من 20 ميجا.");
            using var ms = new MemoryStream();
            await f.CopyToAsync(ms);
            var bytes = ms.ToArray();
            if (!bytes.AsSpan().StartsWith("%PDF-"u8)) return No("في ملف مش PDF حقيقي.");
            buffers.Add(bytes);
        }

        var id = Guid.NewGuid().ToString("N");
        var job = jobs[id] = new Job();
        started = true;
        _ = Task.Run(async () =>
        {
            try
            {
                var pages = buffers.SelectMany(Summarizer.ReadPdf).ToList();
                buffers.Clear();
                var items = await ai.Run(course, pages, p => job.Progress = p);
                job.Progress = "بطبع ملف المذاكرة";
                job.Result = await Renderer.Render(course, items);
                job.Status = "done";
            }
            catch (UserError e) { job.Error = e.Message; job.Status = "error"; }
            catch { job.Error = "التلخيص فشل. جرّب تاني بعد شوية."; job.Status = "error"; }
            finally
            {
                Interlocked.Decrement(ref running);
                await Task.Delay(TimeSpan.FromMinutes(30));
                jobs.TryRemove(id, out _);
            }
        });
        return Results.Json(new { id }, statusCode: 202);
    }
    catch (Exception e) when (e is InvalidDataException or BadHttpRequestException) { return No("الملفات كبيرة أو الطلب تالف."); }
    finally { if (!started) Interlocked.Decrement(ref running); }
});

app.MapGet("/api/jobs/{id}", (string id, string? design) =>
{
    if (!jobs.TryGetValue(id, out var job)) return Results.Json(new { error = "الملف اتمسح أو مش موجود. ارفعه تاني." }, statusCode: 404);
    if (design is null) return Results.Json(new { status = job.Status, progress = job.Progress, error = job.Error });
    return job.Status == "done" && job.Result!.TryGetValue(design, out var pdf)
        ? Results.File(pdf, "application/pdf", $"study-{design}.pdf") : Results.NotFound();
});

Console.WriteLine($"افتح {origin}");
app.Run();
return 0;

class Job
{
    public volatile string Status = "working";
    public string Progress = "بقرا الملف";
    public string? Error;
    public Dictionary<string, byte[]>? Result;
}

class Limiter
{ // 5 في الساعة لكل IP، و50 في اليوم للكل
    readonly Dictionary<string, List<DateTime>> hits = new();
    DateTime day; int total;
    public bool Allow(string ip)
    {
        lock (hits)
        {
            var now = DateTime.UtcNow;
            if (now.Date != day) { day = now.Date; total = 0; hits.Clear(); }
            if (!hits.TryGetValue(ip, out var list)) hits[ip] = list = new();
            list.RemoveAll(t => now - t > TimeSpan.FromHours(1));
            if (list.Count >= 5 || total >= 50) return false;
            list.Add(now); total++;
            return true;
        }
    }
}
