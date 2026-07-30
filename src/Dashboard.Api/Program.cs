using Dashboard.Application;
using Dashboard.Core;
using Dashboard.Hardware;
using Dashboard.Infrastructure;
using Dashboard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using Dashboard.Api;
using System.Net.NetworkInformation;
using System.ComponentModel;
using Microsoft.AspNetCore.Http.Json;
var builder=WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://0.0.0.0:5000");
builder.Services.Configure<JsonOptions>(o=>o.SerializerOptions.PropertyNamingPolicy=System.Text.Json.JsonNamingPolicy.CamelCase);
builder.Services.AddSignalR();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("weather");
builder.Services.AddSingleton<IIntegrationProvider,OpenMeteoWeatherProvider>();
builder.Services.AddSingleton<IWeatherProvider,OpenMeteoWeatherAdapter>();
builder.Services.AddSingleton<IWeatherProvider,WttrAqicnWeatherProvider>();
builder.Services.AddSingleton<WeatherProviderSelector>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o=>{o.LoginPath="/login";o.AccessDeniedPath="/";o.Cookie.Name="Nova.Auth";o.Cookie.HttpOnly=true;o.Cookie.SameSite=SameSiteMode.Lax;o.SlidingExpiration=true;o.ExpireTimeSpan=TimeSpan.FromHours(8);});
builder.Services.AddAuthorization();
builder.Services.AddSingleton<HardwareMonitorClient>();
builder.Services.AddSingleton<IHardwareMonitorService>(sp=>sp.GetRequiredService<HardwareMonitorClient>());
builder.Services.AddSingleton<HardwareServiceRegistration>();
builder.Services.AddSingleton<IMetricProvider,HardwareMetricProvider>();
builder.Services.AddSingleton<IMetricRegistry,MetricRegistry>();
builder.Services.AddSingleton<MetricHistoryService>();
builder.Services.AddSingleton<IMetricHistoryService>(sp=>sp.GetRequiredService<MetricHistoryService>());
builder.Services.AddHostedService(sp=>sp.GetRequiredService<MetricHistoryService>());
builder.Services.AddSingleton<INoteStore,JsonNoteStore>();
builder.Services.AddSingleton<IServiceController,JellyfinController>();
builder.Services.AddSingleton<IPowerController,WindowsPowerController>();
builder.Services.AddSingleton<IAudioController,WindowsAudioController>();
builder.Services.AddSingleton<IVirtualHidService,VirtualHidService>();
builder.Services.AddSingleton<IDesktopStreamingService,DesktopStreamingService>();
builder.Services.AddSingleton<IMediaController,WindowsMediaController>();
builder.Services.AddSingleton<ISystemInfoProvider,WindowsSystemInfoProvider>();
builder.Services.AddHostedService<SensorBroadcaster>();
builder.Services.AddHostedService<WindowsClipboardMonitor>();
builder.Services.AddLogging();
builder.Services.AddDbContext<NovaDbContext>(o=>o.UseSqlite($"Data Source={Path.Combine(builder.Environment.ContentRootPath,"data","nova.db")}"));
builder.Services.AddDbContextFactory<NovaDbContext>(o=>o.UseSqlite($"Data Source={Path.Combine(builder.Environment.ContentRootPath,"data","nova.db")}"));
builder.Services.AddSingleton<ICachedSettingsService, CachedSettingsService>();
builder.Services.AddSingleton<IPasswordHasher,Pbkdf2PasswordHasher>();
builder.Services.AddScoped<UserAdminService>();
builder.Services.AddScoped<UserDashboardService>();
builder.Services.AddScoped<DevelopmentDataSeeder>();
builder.Services.AddScoped<AdminApplicationService>();
builder.Services.AddScoped<RoleAdminService>();
builder.Services.AddScoped<IStartupService,WindowsStartupService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton<AdminSessionStore>();
var app=builder.Build();
app.Use(async (context, next) => { await next(); if (context.Request.Path.StartsWithSegments("/api/hardware") || context.Request.Path.StartsWithSegments("/api/sensors")) app.Logger.LogInformation("Hardware endpoint {Method} {Path} returned {StatusCode}", context.Request.Method, context.Request.Path, context.Response.StatusCode); });
var webRootPath=app.Environment.WebRootPath??Path.Combine(app.Environment.ContentRootPath,"wwwroot");
app.Use(async (context,next)=>{ApplyNoCacheHeaders(context.Response);context.Response.OnStarting(() => { ApplyNoCacheHeaders(context.Response); return Task.CompletedTask; });await next();});
static void ApplyNoCacheHeaders(HttpResponse response){response.Headers.CacheControl="no-store, no-cache, must-revalidate, proxy-revalidate, max-age=0, s-maxage=0";response.Headers.Pragma="no-cache";response.Headers.Expires="-1";response.Headers["Surrogate-Control"]="no-store";response.Headers.Vary="*";}
using(var seedScope=app.Services.CreateScope()){Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath,"data"));var db=seedScope.ServiceProvider.GetRequiredService<NovaDbContext>();db.Database.EnsureCreated();DatabaseSchemaInitializer.EnsureFutureUserTables(db);if(!db.Roles.Any()){db.Roles.AddRange(new RoleEntity{Name="Admin",CreatedAt=DateTimeOffset.UtcNow},new RoleEntity{Name="User",CreatedAt=DateTimeOffset.UtcNow});db.SaveChanges();}if(!db.Users.Any()){var hasher=seedScope.ServiceProvider.GetRequiredService<IPasswordHasher>();var role=db.Roles.Single(x=>x.Name=="Admin");var now=DateTimeOffset.UtcNow;var admin=new UserEntity{Username="admin",DisplayName="Administrator",PasswordHash=hasher.Hash("admin"),CreatedAt=now,UpdatedAt=now,IsActive=true};admin.UserRoles.Add(new UserRoleEntity{Role=role,User=admin});db.Users.Add(admin);db.SaveChanges();}}
if(builder.Configuration.GetValue("Database:SeedDevelopmentUsers",true)){using var developmentSeedScope=app.Services.CreateScope();await developmentSeedScope.ServiceProvider.GetRequiredService<DevelopmentDataSeeder>().SeedAsync();}
// Materialize first-launch defaults once, then apply system-level defaults such as Windows startup.
using(var settingsScope=app.Services.CreateScope())
{
    var settingsDb=settingsScope.ServiceProvider.GetRequiredService<NovaDbContext>();
    var defaults=new Dictionary<string,string>(StringComparer.Ordinal)
    {
        ["startup.enabled"]="true",
        ["registration.enabled"]="false",
        ["dashboard.authRequired"]="false",
        ["features.powerControlDisabled"]="false",
        ["features.touchInputDisabled"]="false",
        ["features.desktopViewDisabled"]="false"
    };
    var existing=await settingsDb.ApplicationSettings.ToDictionaryAsync(x=>x.Key,x=>x.Value,StringComparer.Ordinal);
    foreach(var pair in defaults)
        if(!existing.ContainsKey(pair.Key))settingsDb.ApplicationSettings.Add(new ApplicationSettingEntity{Key=pair.Key,Value=pair.Value,UpdatedAt=DateTimeOffset.UtcNow});
    if(settingsDb.ChangeTracker.HasChanges())await settingsDb.SaveChangesAsync();
    var startupEnabled=existing.TryGetValue("startup.enabled",out var startupValue)?startupValue:defaults["startup.enabled"];
    if(string.Equals(startupEnabled,"true",StringComparison.OrdinalIgnoreCase))
        await settingsScope.ServiceProvider.GetRequiredService<IStartupService>().SetAsync(true,CancellationToken.None);
}
app.UseDefaultFiles(); app.UseStaticFiles(); app.UseAuthentication(); app.UseAuthorization();
app.Use(async (context,next)=>{if(context.Request.Path.StartsWithSegments("/admin-panel")){if(!(context.User.Identity?.IsAuthenticated??false)){context.Response.Redirect("/login?returnUrl="+Uri.EscapeDataString(context.Request.Path+context.Request.QueryString));return;}if(!context.User.IsInRole("Admin")){context.Response.Redirect("/");return;}}var publicPath=context.Request.Path.StartsWithSegments("/login")||context.Request.Path.StartsWithSegments("/register")||context.Request.Path.StartsWithSegments("/auth")||context.Request.Path.StartsWithSegments("/api/auth")||context.Request.Path.StartsWithSegments("/admin-panel")||context.Request.Path.StartsWithSegments("/api/admin");if(!publicPath&&context.User.Identity?.IsAuthenticated!=true){var settings=context.RequestServices.GetRequiredService<ICachedSettingsService>();if(await settings.IsDashboardAuthRequiredAsync(context.RequestAborted)){if(context.Request.Path.StartsWithSegments("/api")||!HttpMethods.IsGet(context.Request.Method)){context.Response.StatusCode=StatusCodes.Status401Unauthorized;context.Response.ContentType="application/json";await context.Response.WriteAsJsonAsync(new {error="Unauthorized",code="DASHBOARD_LOCKED",message="Authentication is required to access dashboard resources."},context.RequestAborted);}else context.Response.Redirect("/login?returnUrl="+Uri.EscapeDataString(context.Request.Path+context.Request.QueryString));return;}}await next();});
app.MapGet("/login",(HttpContext c)=>c.User.Identity?.IsAuthenticated==true?Results.Redirect("/"):Results.File(Path.Combine(webRootPath,"auth","login.html"),"text/html"));
app.MapGet("/register",async(HttpContext c,ICachedSettingsService settings,CancellationToken ct)=>{if(c.User.Identity?.IsAuthenticated==true)return Results.Redirect("/");return !await settings.IsRegistrationEnabledAsync(ct)?Results.Redirect("/login?registration=disabled"):Results.File(Path.Combine(webRootPath,"auth","register.html"),"text/html");});
app.MapGet("/api/auth/me",(HttpContext c)=>Results.Ok(new {authenticated=c.User.Identity?.IsAuthenticated==true,username=c.User.Identity?.Name,roles=c.User.Claims.Where(x=>x.Type==ClaimTypes.Role).Select(x=>x.Value)}));
app.MapGet("/api/auth/registration-status",async(ICachedSettingsService settings,CancellationToken ct)=>Results.Ok(new {enabled=await settings.IsRegistrationEnabledAsync(ct)}));
app.MapPost("/api/auth/login",async(HttpContext c,LoginRequest r,AuthService auth,NovaDbContext db,CancellationToken ct)=>{var user=await auth.ValidateAsync(r.Username,r.Password,ct);if(user is null)return Results.Json(new {message="Invalid username or password."},statusCode:StatusCodes.Status401Unauthorized);var claims=new List<Claim>{new(ClaimTypes.Name,user.Username),new(ClaimTypes.NameIdentifier,user.Id.ToString())};claims.AddRange(user.UserRoles.Select(x=>new Claim(ClaimTypes.Role,x.Role.Name)));await c.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,new ClaimsPrincipal(new ClaimsIdentity(claims,CookieAuthenticationDefaults.AuthenticationScheme)),new AuthenticationProperties{IsPersistent=r.RememberMe,ExpiresUtc=AuthHelpers.GetSessionExpiry(await db.ApplicationSettings.AsNoTracking().FirstOrDefaultAsync(x=>x.Key=="session.timeout",ct),r.RememberMe)});return Results.Ok(new {redirect=string.IsNullOrWhiteSpace(r.ReturnUrl)?"/":r.ReturnUrl});});
app.MapPost("/api/auth/logout",async(HttpContext c)=>{await c.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);return Results.NoContent();});
app.MapPost("/api/auth/register",async(HttpContext c,RegisterRequest r,NovaDbContext db,IPasswordHasher hasher,ICachedSettingsService settings,CancellationToken ct)=>{if(!await settings.IsRegistrationEnabledAsync(ct))return Results.StatusCode(StatusCodes.Status403Forbidden);var username=r.Username?.Trim()??"";if(string.IsNullOrWhiteSpace(username)||username.Length<3||username.Length>32||!System.Text.RegularExpressions.Regex.IsMatch(username,"^[A-Za-z0-9_.-]+$"))return Results.BadRequest(new{message="Username must be 3–32 characters and use only letters, numbers, dots, underscores, or hyphens.",field="username"});if(string.IsNullOrWhiteSpace(r.DisplayName))return Results.BadRequest(new{message="Display name is required.",field="displayName"});if(string.IsNullOrWhiteSpace(r.Password)||r.Password.Length<4)return Results.BadRequest(new{message="Password must be at least 4 characters.",field="password"});if(r.Password!=r.ConfirmPassword)return Results.BadRequest(new{message="Passwords do not match.",field="confirmPassword"});if(await db.Users.AnyAsync(x=>x.Username.ToLower()==username.ToLower(),ct))return Results.BadRequest(new{message="Username is already taken.",field="username"});var role=await db.Roles.SingleAsync(x=>x.Name=="User",ct);var now=DateTimeOffset.UtcNow;var user=new UserEntity{Username=username,DisplayName=r.DisplayName.Trim(),PasswordHash=hasher.Hash(r.Password),CreatedAt=now,UpdatedAt=now,IsActive=true};user.UserRoles.Add(new UserRoleEntity{User=user,Role=role});db.Users.Add(user);await db.SaveChangesAsync(ct);var claims=new[]{new Claim(ClaimTypes.Name,user.Username),new Claim(ClaimTypes.NameIdentifier,user.Id.ToString()),new Claim(ClaimTypes.Role,"User")};await c.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,new ClaimsPrincipal(new ClaimsIdentity(claims,CookieAuthenticationDefaults.AuthenticationScheme)),new AuthenticationProperties{IsPersistent=false});return Results.Ok(new{redirect="/"});});
app.MapGet("/admin-panel",()=>Results.File(Path.Combine(webRootPath,"admin-panel","index.html"),"text/html"));
app.MapGet("/admin-panel/users",()=>Results.File(Path.Combine(webRootPath,"admin-panel","index.html"),"text/html"));
app.MapPost("/api/admin/auth/login",async(LoginRequest r,AuthService auth,AdminSessionStore sessions,CancellationToken ct)=>{var user=await auth.ValidateAsync(r.Username,r.Password,ct);return user is null?Results.Unauthorized():Results.Ok(new{token=sessions.Create(user.Id),displayName=user.DisplayName});});
app.MapPost("/api/admin/auth/session",(HttpContext c,AdminSessionStore sessions)=>{if(c.User.Identity?.IsAuthenticated!=true||!c.User.IsInRole("Admin"))return Results.Unauthorized();var id=int.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);return Results.Ok(new{token=sessions.Create(id)});});
app.MapPost("/api/admin/auth/logout",async(HttpContext context,AdminSessionStore sessions)=>{sessions.Remove(context.Request.Headers.Authorization);await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);return Results.NoContent();});
app.MapGet("/api/user/dashboard-state",async(HttpContext c,UserDashboardService service,CancellationToken ct)=>{if(c.User.Identity?.IsAuthenticated!=true)return Results.Unauthorized();var id=int.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);return Results.Ok(await service.GetAsync(id,ct));});
app.MapPut("/api/user/dashboard-state",async(HttpContext c,UserDashboardService service,UserDashboardStateDto state,CancellationToken ct)=>{if(c.User.Identity?.IsAuthenticated!=true)return Results.Unauthorized();var id=int.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);await service.SaveAsync(id,state,ct);return Results.NoContent();});
app.MapGet("/api/admin/overview",async(HttpRequest req,AdminSessionStore sessions,AdminApplicationService service,IHostEnvironment env,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();return Results.Ok(await service.OverviewAsync(env.EnvironmentName,Path.Combine(env.ContentRootPath,"data","nova.db"),ct));});
app.MapGet("/api/admin/diagnostics",async(HttpRequest req,AdminSessionStore sessions,AdminApplicationService service,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();return Results.Ok(await service.DiagnosticsAsync(ct));});
app.MapPost("/api/admin/diagnostics/clear-cache",(HttpRequest req,AdminSessionStore sessions,ICachedSettingsService settings,ILogger<Program> logger)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();settings.InvalidateAllCaches();logger.LogInformation("Admin manually purged server-side application cache.");return Results.Ok(new {success=true,message="Server-side memory cache successfully purged.",timestamp=DateTimeOffset.UtcNow});});
app.MapGet("/api/admin/settings/application",async(HttpRequest req,AdminSessionStore sessions,AdminApplicationService service,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();return Results.Ok(await service.SettingsAsync(ct));});
app.MapPost("/api/admin/settings/application",async(HttpRequest req,AdminSessionStore sessions,AdminApplicationService service,ApplicationSettingRequest r,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();try{await service.SetAsync(r.Key,r.Value,ct);return Results.Ok(new {saved=true});}catch(ArgumentException e){return Results.BadRequest(new{message=e.Message});}});
app.MapGet("/api/admin/roles",async(HttpRequest req,AdminSessionStore sessions,RoleAdminService roles,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();return Results.Ok(await roles.ListAsync(ct));});
app.MapPost("/api/admin/roles",async(HttpRequest req,AdminSessionStore sessions,RoleAdminService roles,RoleRequest r,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();try{return Results.Ok(await roles.CreateAsync(r.Name,ct));}catch(UserValidationException e){return Results.BadRequest(new{message=e.Message,field=e.Field});}});
app.MapPut("/api/admin/roles/{id:int}",async(HttpRequest req,AdminSessionStore sessions,int id,RoleAdminService roles,RoleRequest r,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();try{var result=await roles.RenameAsync(id,r.Name,ct);return result is null?Results.NotFound():Results.Ok(result);}catch(UserValidationException e){return Results.BadRequest(new{message=e.Message,field=e.Field});}});
app.MapPost("/api/admin/roles/assign",async(HttpRequest req,AdminSessionStore sessions,RoleAdminService roles,AssignRoleRequest r,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();return await roles.AssignAsync(r.UserId,r.RoleId,ct)?Results.Ok():Results.NotFound();});
app.MapGet("/api/admin/settings/startup",async(HttpRequest req,AdminSessionStore sessions,IStartupService startup,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();return Results.Ok(await startup.GetAsync(ct));});
app.MapPost("/api/admin/settings/startup",async(HttpRequest req,AdminSessionStore sessions,IStartupService startup,StartupRequest r,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();return Results.Ok(await startup.SetAsync(r.Enabled,ct));});
app.MapGet("/api/admin/users",async(HttpRequest req,AdminSessionStore sessions,UserAdminService users,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();return Results.Ok(await users.ListAsync(ct));});
app.MapPost("/api/admin/users",async(HttpRequest req,AdminSessionStore sessions,UserAdminService users,AdminUserRequest r,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out _))return Results.Unauthorized();try{return Results.Ok(await users.SaveAsync(r.Id,r.Username,r.DisplayName,r.Password,r.IsActive,r.Role,ct));}catch(UserValidationException e){return Results.BadRequest(new {message=e.Message,field=e.Field});}catch(Microsoft.EntityFrameworkCore.DbUpdateException){return Results.BadRequest(new {message="Username is already taken.",field="username"});}});
app.MapDelete("/api/admin/users/{id:int}",async(HttpRequest req,AdminSessionStore sessions,int id,UserAdminService users,CancellationToken ct)=>{if(!sessions.TryGet(req.Headers.Authorization,out var requesterId))return Results.Unauthorized();try{return await users.DeleteAsync(id,requesterId,ct)?Results.NoContent():Results.NotFound();}catch(UserValidationException e){return Results.BadRequest(new {message=e.Message,field=e.Field});}});
app.MapGet("/api/features",async(ICachedSettingsService settings,CancellationToken ct)=>Results.Ok(new {powerControlDisabled=await settings.IsFeatureDisabledAsync("features.powerControlDisabled",ct),touchInputDisabled=await settings.IsFeatureDisabledAsync("features.touchInputDisabled",ct),desktopViewDisabled=await settings.IsFeatureDisabledAsync("features.desktopViewDisabled",ct)}));
app.MapGet("/api/metrics/definitions",(IMetricRegistry registry)=>Results.Ok(registry.GetDefinitions()));
app.MapGet("/api/metrics/values",async(IMetricRegistry registry,HardwareMonitorClient client,CancellationToken ct)=>{await client.GetCurrentAsync(ct);return client.Health.IsHealthy?Results.Ok(await registry.GetValuesAsync(ct)):Results.Json(new {error="Hardware Monitor: Offline",code="HARDWARE_SERVICE_OFFLINE"},statusCode:StatusCodes.Status503ServiceUnavailable);});
app.MapGet("/api/metrics/{metricId}",async(string metricId,IMetricRegistry registry,CancellationToken ct)=>{var value=await registry.GetValueAsync(metricId,ct);return value is null?Results.NotFound():Results.Ok(value);});
app.MapGet("/api/metrics/{metricId}/history",(string metricId,string? range,IMetricHistoryService history)=>{var duration=(range?.ToLowerInvariant()) switch {"hour"=>TimeSpan.FromHours(1),"day"=>TimeSpan.FromDays(1),_=>TimeSpan.FromMinutes(1)};return Results.Ok(history.GetHistory(metricId,duration));});
app.MapGet("/api/integration-providers",(IEnumerable<IIntegrationProvider> providers)=>Results.Ok(providers.Select(x=>new{x.Id,x.Name,x.Description,x.Icon,category=x.Category,fields=x.ConfigurationFields})));
app.MapGet("/api/weather",async(string? location,string? provider,WeatherProviderSelector selector,CancellationToken ct)=>{try{return Results.Ok(await selector.GetAsync(provider??"open-meteo",location??"Amsterdam",ct));}catch(Exception){return Results.Problem("The selected weather provider is currently unavailable.",statusCode:503);}});
app.MapGet("/api/quote",async(IHttpClientFactory clients,CancellationToken ct)=>{try{using var response=await clients.CreateClient("weather").GetAsync("https://zenquotes.io/api/today",ct);if(!response.IsSuccessStatusCode)return Results.Json(new{message="Quote unavailable"},statusCode:(int)response.StatusCode);var json=await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct);var item=json[0];return Results.Ok(new{text=item.GetProperty("q").GetString(),author=item.GetProperty("a").GetString()});}catch{return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);}});
app.MapGet("/api/health",()=>Results.Ok(new {status="ok",time=DateTimeOffset.Now}));
app.MapGet("/api/settings",()=>Results.Ok(DashboardDefaults.Settings));
app.MapGet("/api/hardware/ping",()=>Results.Ok(new {status="backend-reachable",time=DateTimeOffset.UtcNow}));
app.MapGet("/api/hardware/status",async(HardwareMonitorClient client,HardwareServiceRegistration registration,CancellationToken ct)=>{var service=await registration.GetStatusAsync(ct);var state=await client.GetCurrentAsync(ct);return Results.Ok(new { service, health=client.Health, compatible=client.Health.ApiVersion==HardwareMonitoringProtocol.ApiVersion && client.Health.IsHealthy, sample=new { cpuTemperature=state.Snapshot.Cpu.Temperature,cpuUsage=state.Snapshot.Cpu.Usage,memoryUsed=state.Snapshot.Memory.Used,memoryTotal=state.Snapshot.Memory.Total,gpuTemperature=state.Snapshot.Gpu.Temperature,driveCount=state.Snapshot.Drives.Count } });});
app.MapPost("/api/hardware/install",async(HardwareServiceRegistration registration,CancellationToken ct)=>Results.Ok(await registration.InstallOrRepairAsync(ct)));
app.MapPost("/api/hardware/repair",async(HardwareServiceRegistration registration,CancellationToken ct)=>Results.Ok(await registration.InstallOrRepairAsync(ct)));
app.MapPost("/api/hardware/remove",async(HardwareServiceRegistration registration,CancellationToken ct)=>Results.Ok(await registration.RemoveAsync(ct)));
app.MapGet("/api/sensors",async(IMetricRegistry registry,HardwareMonitorClient client,CancellationToken ct)=>{var state=await registry.GetHardwareStateAsync(ct);return client.Health.IsHealthy&&state is not null?Results.Ok(state.Snapshot):Results.Json(new {error="Hardware Monitoring Service is required",code="HARDWARE_SERVICE_OFFLINE",detail=client.Health.Detail},statusCode:StatusCodes.Status503ServiceUnavailable);});
app.MapGet("/api/metrics",async(IHardwareMonitorService monitor,HardwareMonitorClient client,CancellationToken ct)=>{var state=await monitor.GetCurrentAsync(ct);return client.Health.IsHealthy?Results.Ok(state):Results.Json(new {error="Hardware Monitor: Offline",code="HARDWARE_SERVICE_OFFLINE"},statusCode:StatusCodes.Status503ServiceUnavailable);});
app.MapGet("/api/notes",async(INoteStore s,CancellationToken ct)=>Results.Ok(await s.GetAllAsync(ct)));
app.MapPost("/api/notes",async(NoteRequest r,INoteStore s,CancellationToken ct)=>{if(string.IsNullOrWhiteSpace(r.Content))return Results.BadRequest("Content is required.");var n=new Note(r.Id??Guid.NewGuid(),string.IsNullOrWhiteSpace(r.Title)?"Untitled":r.Title.Trim(),r.Content.Trim(),DateTimeOffset.Now);return Results.Ok(await s.SaveAsync(n,ct));});
app.MapDelete("/api/notes/{id:guid}",async(Guid id,INoteStore s,CancellationToken ct)=>await s.DeleteAsync(id,ct)?Results.NoContent():Results.NotFound());
app.MapGet("/api/services/jellyfin",async(IServiceController s,CancellationToken ct)=>Results.Ok(await s.GetStatusAsync(ct)));
app.MapPost("/api/services/jellyfin/{action}",async(string action,IServiceController s,CancellationToken ct)=>!new[]{"start","stop","restart"}.Contains(action.ToLowerInvariant())?Results.BadRequest("Allowed actions: start, stop, restart"):Results.Ok(await s.ExecuteAsync(action,ct)));
app.MapGet("/api/access-url", (HttpContext context) => { var port = context.Request.Host.Port ?? (context.Request.IsHttps ? 443 : 80); var address = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a) && !a.ToString().StartsWith("169.254.")); var host = address?.ToString() ?? context.Request.Host.Host; var url = $"{context.Request.Scheme}://{host}:{port}/"; return Results.Ok(new { url }); });
app.MapGet("/api/media",async(IMediaController m,CancellationToken ct)=>Results.Ok(await m.GetAsync(ct)));
app.MapPost("/api/media/{action}",async(string action,IMediaController m,CancellationToken ct)=>Results.Ok(await m.ControlAsync(action,ct)));
app.MapGet("/api/system-info",async(ISystemInfoProvider s,CancellationToken ct)=>Results.Ok(await s.GetAsync(ct)));
app.MapGet("/api/desktop/info",async(IDesktopStreamingService desktop,ICachedSettingsService settings,CancellationToken ct)=>await settings.IsFeatureDisabledAsync("features.desktopViewDisabled",ct)?Results.StatusCode(StatusCodes.Status404NotFound):Results.Ok(desktop.GetInfo()));
app.MapGet("/api/desktop/preview",async(int? scale,int? quality,IDesktopStreamingService desktop,ICachedSettingsService settings,CancellationToken ct)=>{if(await settings.IsFeatureDisabledAsync("features.desktopViewDisabled",ct))return Results.NotFound();try{return Results.File(await desktop.CaptureJpegAsync(scale??70,quality??85,ct),"image/bmp");}catch(PlatformNotSupportedException e){return Results.Problem(e.Message,statusCode:501);}});
app.MapPost("/api/input/mouse/move",async(MouseMoveRequest r,IVirtualHidService h,ICachedSettingsService settings,CancellationToken ct)=>{if(await settings.IsFeatureDisabledAsync("features.touchInputDisabled",ct))return Results.NotFound();await h.MoveMouseAsync(r.Dx,r.Dy,ct);return Results.Ok();});
app.MapPost("/api/input/mouse/button",async(MouseButtonRequest r,IVirtualHidService h,ICachedSettingsService settings,CancellationToken ct)=>{if(await settings.IsFeatureDisabledAsync("features.touchInputDisabled",ct))return Results.NotFound();await h.MouseButtonAsync(r.Button,r.Pressed,ct);return Results.Ok();});
app.MapPost("/api/input/mouse/scroll",async(ScrollRequest r,IVirtualHidService h,ICachedSettingsService settings,CancellationToken ct)=>{if(await settings.IsFeatureDisabledAsync("features.touchInputDisabled",ct))return Results.NotFound();await h.ScrollAsync(r.Amount,ct);return Results.Ok();});
app.MapPost("/api/input/keyboard/key",async(KeyRequest r,IVirtualHidService h,ICachedSettingsService settings,CancellationToken ct)=>{if(await settings.IsFeatureDisabledAsync("features.touchInputDisabled",ct))return Results.NotFound();await h.KeyAsync(r.Key,r.Pressed,ct);return Results.Ok();});
app.MapPost("/api/input/release",async(IVirtualHidService h,ICachedSettingsService settings,CancellationToken ct)=>{if(await settings.IsFeatureDisabledAsync("features.touchInputDisabled",ct))return Results.NotFound();await h.ReleaseAllAsync(ct);return Results.Ok();});
app.MapGet("/api/audio",async(IAudioController a,CancellationToken ct)=>Results.Ok(await a.GetAsync(ct)));
app.MapPost("/api/audio/volume",async(AudioRequest r,IAudioController a,CancellationToken ct)=>Results.Ok(await a.SetVolumeAsync(r.Volume,ct)));
app.MapPost("/api/audio/mute",async(MuteRequest r,IAudioController a,CancellationToken ct)=>Results.Ok(await a.SetMuteAsync(r.Muted,ct)));
app.MapPost("/api/power/{action}",async(string action,IPowerController p,ICachedSettingsService settings,CancellationToken ct)=>{if(await settings.IsFeatureDisabledAsync("features.powerControlDisabled",ct))return Results.NotFound();var normalized=action.ToLowerInvariant();if(!new[]{"shutdown","restart","sleep","hibernate","lock"}.Contains(normalized))return Results.BadRequest(new{success=false,message="Unsupported power action."});_ = Task.Run(async()=>{try{await Task.Delay(100);await p.ExecuteAsync(normalized,CancellationToken.None);}catch(Exception ex){Console.Error.WriteLine($"Power action {normalized} failed after acknowledgement: {ex.Message}");}});return Results.Ok(new{success=true,action=normalized});});
app.MapHub<SensorHub>("/hubs/sensors");
app.MapFallbackToFile("index.html");
app.Run();
