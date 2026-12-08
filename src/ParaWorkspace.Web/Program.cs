using IPAddress = System.Net.IPAddress;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.JSInterop;
using ParaWorkspace.Desktop.Agent;
using ParaWorkspace.Desktop.Core;
using ParaWorkspace.Desktop.Infrastructure;
using ParaWorkspace.Web;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"))
        ? AppContext.BaseDirectory : null
});
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
var origin = new Uri(builder.Configuration["Workspace:Url"] ?? "http://localhost:5268/");
if (origin.Scheme != "https" && !(origin.IsLoopback && origin.Scheme == "http")
    || origin.PathAndQuery != "/" || origin.Fragment.Length != 0 || origin.UserInfo.Length != 0)
    throw new InvalidOperationException("Web 地址须为本机 HTTP 或指定主机的 HTTPS 根地址。");

var vault = new WindowsCredentialStore(builder.Environment.EnvironmentName);
const string passwordKey = "web-login-verifier";
var hasher = new PasswordHasher<string>();
if (args.Contains("--set-password", StringComparer.Ordinal))
{
    Console.Write("设置 Web 登录密码（至少 12 个字符）：");
    var password = LoginPage.ReadPassword();
    if (password.Length is < 12 or > 1024) throw new InvalidOperationException("密码长度须为 12 至 1024 个字符。");
    await vault.SetAsync(passwordKey, hasher.HashPassword("owner", password));
    Console.WriteLine("Web 密码已设置。");
    return;
}
builder.WebHost.UseUrls(origin.AbsoluteUri);
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/login";
    options.Cookie.Name = "ParaWorkspace.Web.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = origin.Scheme == "https" ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events.OnValidatePrincipal = async context =>
    {
        var encoded = await vault.GetAsync(passwordKey);
        if (encoded is null || context.Principal?.FindFirstValue("version") != LoginPage.Version(encoded))
            context.RejectPrincipal();
    };
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("login", limiter =>
    {
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.PermitLimit = 10;
        limiter.QueueLimit = 0;
    });
});
builder.Services.AddAuthorization();
builder.WebHost.UseStaticWebAssets();
builder.Services.AddRazorComponents().AddInteractiveServerComponents(options =>
{
    options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(10);
});
builder.Services.AddDesktopInfrastructure(builder.Configuration);
builder.Services.AddSingleton<ISecureCredentialStore>(vault);
builder.Services.AddScoped<IProjectPicker, HostProjectPicker>();
builder.Services.AddSingleton(new CodexRuntimeOptions());
builder.Services.AddSingleton(new CodexExecutableDiscovery(() => CodexUserConfig.TryGetCliPath()));
builder.Services.AddSingleton<IMcpHttpRelay, McpHttpRelay>();
builder.Services.AddSingleton<CodexDesktopRuntime>();
builder.Services.AddSingleton<IAgentRuntime>(sp => sp.GetRequiredService<CodexDesktopRuntime>());
builder.Services.AddSingleton(new MessagesRuntimeOptions());
builder.Services.AddSingleton<MessagesDesktopRuntime>();
builder.Services.AddSingleton(sp =>
{
    var registry = new AgentRuntimeRegistry();
    registry.Register(AgentKind.Codex, sp.GetRequiredService<CodexDesktopRuntime>());
    registry.Register(AgentKind.Claude, sp.GetRequiredService<MessagesDesktopRuntime>());
    return registry;
});
builder.Services.AddScoped<AgentRunCoordinator>();

var app = builder.Build();
app.UseRouting();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    var request = context.Request;
    if (!string.Equals(request.Host.Host, origin.Host, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(request.Scheme, origin.Scheme, StringComparison.OrdinalIgnoreCase)
        || (origin.IsLoopback && context.Connection.RemoteIpAddress is { } ip && !IPAddress.IsLoopback(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip))
        || (request.Headers.TryGetValue("Origin", out var source) &&
            !string.Equals(source.ToString(), origin.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    context.Response.Headers["Content-Security-Policy"] = "frame-ancestors 'none'; base-uri 'self'";
    context.Response.Headers["Cache-Control"] = "no-store";
    if (!request.Path.Equals("/login") && context.User.Identity?.IsAuthenticated != true)
    {
        if (request.Path == "/") context.Response.Redirect("/login");
        else context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    await next();
});
app.UseAuthorization();
app.UseAntiforgery();
app.UseRateLimiter();
app.MapGet("/login", async (HttpContext context, IAntiforgery antiforgery) =>
    LoginPage.Render(context, antiforgery, await vault.GetAsync(passwordKey) is not null));
app.MapPost("/login", async (HttpContext context, IAntiforgery antiforgery) =>
{
    if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();
    var encoded = await vault.GetAsync(passwordKey);
    var password = (await context.Request.ReadFormAsync())["password"].ToString();
    if (encoded is null || password.Length > 1024 ||
        hasher.VerifyHashedPassword("owner", encoded, password) == PasswordVerificationResult.Failed)
        return LoginPage.Render(context, antiforgery, encoded is not null, "密码无效。", 401);
    var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "owner"),
        new Claim("version", LoginPage.Version(encoded)) }, CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(new ClaimsPrincipal(identity));
    return Results.Redirect("/");
}).RequireRateLimiting("login");
app.MapPost("/logout", async (HttpContext context, IAntiforgery antiforgery) =>
{
    if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();
    await context.SignOutAsync();
    return Results.Redirect("/login");
});
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode().RequireAuthorization()
    .Add(endpoint =>
    {
        foreach (var transport in endpoint.Metadata.OfType<HttpConnectionDispatcherOptions>())
            transport.CloseOnAuthenticationExpiration = true;
    });
app.Run();

internal sealed class HostProjectPicker(IJSRuntime js) : IProjectPicker
{
    public async Task<string?> PickFolderAsync(CancellationToken ct = default)
    {
        var path = await js.InvokeAsync<string?>("prompt", ct, "请输入运行 Web 服务的主机上的项目绝对路径");
        if (string.IsNullOrWhiteSpace(path)) return null;
        path = path.Trim().Trim('"');
        if (Path.IsPathFullyQualified(path) && Directory.Exists(path)) return Path.GetFullPath(path);
        await js.InvokeVoidAsync("alert", ct, "请输入主机上已存在的目录的绝对路径。");
        return null;
    }
}
