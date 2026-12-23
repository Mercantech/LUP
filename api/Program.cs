using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Api.Deployments;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Ctf.Labs;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Emojis;
using Mercantec.Tech.Api.Integrations.Azure;
using Mercantec.Tech.Api.Integrations.Evaluations;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Integrations.Lectio;
using Mercantec.Tech.Api.Integrations.OpenAI;
using Mercantec.Tech.Api.Integrations.Samspil;
using Mercantec.Tech.Api.Ai.EditorRuns;
using Mercantec.Tech.Api.KnowledgeChecks;
using Mercantec.Tech.Api.SocialGames;
using Mercantec.Tech.Api.Services;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Api.Storage.CharacterOriginals;
using Mercantec.Tech.Api.Mcp;
using Mercantec.Tech.Api.Wordle;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Threading.RateLimiting;

if (args is ["character-originals", "verify"] or ["character-originals", "import", _])
{
    var storageConfiguration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
    await CharacterOriginalImport.RunAsync(storageConfiguration, args.Length == 3 ? args[2] : null);
    return;
}

if (args.Length > 0 && args[0] == "knowledge-checks")
{
    var commandConfiguration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
    Environment.ExitCode = await KnowledgeCheckSeriesPublisher.RunCommandAsync(args, commandConfiguration);
    return;
}

var builder = WebApplication.CreateBuilder(args);

if (builder.Configuration.GetValue<bool>("PreviewConverter:Only"))
{
    builder.Services.AddHostedService<PreviewConverter>();
    var converter = builder.Build();
    await converter.RunAsync();
    return;
}

builder.Services.AddControllers();
builder.Services.AddEvaluations(builder.Configuration["Eval:ApiUrl"]);
var ctfEnabled = builder.Configuration.GetValue("Ctf:Enabled", builder.Environment.IsDevelopment())
    && !builder.Configuration.GetValue<bool>("PreviewWorker:Only");
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AchievementFeed>();
builder.Services.AddSingleton<IDokployReader, DokployReader>();
builder.Services.AddSingleton<IDeploymentGitHub, DeploymentGitHub>();
builder.Services.AddSingleton<DeploymentMonitoring>();
builder.Services.AddScoped<DeploymentCatalog>();
foreach (var name in new[] { DokployReader.ClientName, DeploymentGitHub.ClientName, DeploymentMonitoring.ClientName })
    builder.Services.AddHttpClient(name, client =>
    {
        client.Timeout = TimeSpan.FromSeconds(name == DeploymentMonitoring.ClientName ? 40 : 10);
    }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        .RemoveAllLoggers();
builder.Services.AddSingleton<IOlcFeed, OlcFeed>();
builder.Services.AddScoped<OlcDisplayStore>();
builder.Services.AddScoped<OlcScreenStore>();
if (!builder.Configuration.GetValue<bool>("PreviewWorker:Only"))
    builder.Services.AddHostedService<OlcScreenCleanup>();
builder.Services.AddScoped<OlcTeachers>();
builder.Services.AddScoped<OlcSchedule>();
builder.Services.AddHttpClient<OlcDeployments>(client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    .RemoveAllLoggers();
builder.Services.AddSingleton(new Mercantec.Tech.Api.Ctf.CtfAvailability(ctfEnabled));
if (ctfEnabled) builder.Services.AddCtfLabs();
builder.Services.AddRateLimiter(options => options.AddFixedWindowLimiter("olc-code", limiter =>
{
    limiter.PermitLimit = 20;
    limiter.Window = TimeSpan.FromMinutes(1);
}));
builder.Services.AddCity();
builder.Services.AddRateLimiter(options => options.AddPolicy("ctf-answers", context =>
    RateLimitPartition.GetFixedWindowLimiter(Mercantec.Tech.Api.Auth.UserClaims.GetSub(context.User) ?? Guid.Empty,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 45, Window = TimeSpan.FromMinutes(1) })));
builder.Services.AddScoped<Mercantec.Tech.Api.Easter.IEasterHuntService, Mercantec.Tech.Api.Easter.EasterHuntService>();
builder.Services.AddLiveQuiz();
builder.Services.AddSocialGames();
builder.Services.AddWordle();
builder.Services.AddSingleton<Mercantec.Tech.Api.Updates.PlatformUpdatesFeed>();
builder.Services.Configure<Mercantec.Tech.Api.Updates.Automation.PlatformUpdatesAutomationOptions>(
    builder.Configuration.GetSection("PlatformUpdatesAutomation"));
builder.Services.AddSingleton<Mercantec.Tech.Api.Updates.Automation.IDeploymentRevision,
    Mercantec.Tech.Api.Updates.Automation.DeploymentRevision>();
builder.Services.AddSingleton<Mercantec.Tech.Api.Updates.Automation.PlatformUpdatesAutomationStore>();
builder.Services.AddSingleton<Mercantec.Tech.Api.Updates.Automation.PlatformUpdatesAutomationKey>();
builder.Services.AddScoped<Mercantec.Tech.Api.Updates.Automation.PlatformUpdatesAutomationAnalyzer>();
builder.Services.AddNotionMcp();
builder.Services.AddSingleton<Mercantec.Tech.Api.Rlgl.RlglGame>();
builder.Services.AddSingleton<Mercantec.Tech.Api.Rlgl.RlglDeviceKey>();
// Arena rooms and simulation share a single authoritative process.
builder.Services.AddSingleton<Mercantec.Tech.Api.Arena.ArenaRoomService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<Mercantec.Tech.Api.Arena.ArenaRoomService>());
builder.Services.Configure<Mercantec.Tech.Api.HomeGame.HomeGameOptions>(builder.Configuration.GetSection("HomeGame"));
const string homeGameConnectionFile = "/run/lup-home-game/connection.json";
if (File.Exists(homeGameConnectionFile))
{
    var homeGameConnection = new ConfigurationBuilder()
        .AddJsonFile(homeGameConnectionFile, optional: false, reloadOnChange: false).Build();
    builder.Services.Configure<Mercantec.Tech.Api.HomeGame.HomeGameOptions>(homeGameConnection.GetRequiredSection("HomeGame"));
}
builder.Services.AddScoped<Mercantec.Tech.Api.HomeGame.HomeGameStore>();
builder.Services.AddSingleton<Mercantec.Tech.Api.HomeGame.HomeRunnerClient>();
builder.Services.AddSingleton<Mercantec.Tech.Api.HomeGame.HomeRunCoordinator>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<Mercantec.Tech.Api.HomeGame.HomeRunCoordinator>());
builder.Services.AddHttpClient("home-game", client => client.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(sp => Mercantec.Tech.Api.HomeGame.HomeRunnerClient.CreateHttpHandler(
        sp.GetRequiredService<IOptions<Mercantec.Tech.Api.HomeGame.HomeGameOptions>>().Value.RunnerCertSha256));
builder.Services.AddScoped<Mercantec.Tech.Api.Notebooks.NotebookAccess>();
builder.Services.AddHostedService<Mercantec.Tech.Api.References.ReferenceBackfill>();
builder.Services.AddScoped<Mercantec.Tech.Api.Drawings.DrawingAccess>();
builder.Services.AddScoped<Mercantec.Tech.Api.Drawings.DrawingService>();
builder.Services.AddSingleton<Mercantec.Tech.Api.Notebooks.NotebookServiceKey>();
builder.Services.AddHttpClient<Mercantec.Tech.Api.Notebooks.NotebookEngineClient>(client => client.Timeout = TimeSpan.FromSeconds(30));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    foreach (var address in (builder.Configuration["ReverseProxy:KnownProxies"] ?? "")
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        options.KnownProxies.Add(System.Net.IPAddress.Parse(address));
});

var protection = builder.Services.AddDataProtection();
if (builder.Configuration["DataProtection:KeyDirectory"] is { Length: > 0 } keyDirectory)
    protection.PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
builder.Services.AddScoped<Mercantec.Tech.Api.Learning.CourseAccess>();
builder.Services.AddScoped<Mercantec.Tech.Api.Learning.FileAuthorization>();
builder.Services.Configure<Mercantec.Tech.Api.Speech.RouletteSpeechOptions>(
    builder.Configuration.GetSection(Mercantec.Tech.Api.Speech.RouletteSpeechOptions.SectionName));
builder.Services.AddHttpClient("rost", client => client.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false });
builder.Services.AddSingleton<Mercantec.Tech.Api.Speech.IRouletteSpeechGenerator, Mercantec.Tech.Api.Speech.RostSpeechGenerator>();
builder.Services.AddSingleton<Mercantec.Tech.Api.Speech.RouletteSpeechService>();
builder.Services.AddHostedService<NotionUploadCleanup>();
if (builder.Configuration.GetValue<bool>("PreviewWorker:Enabled"))
{
    builder.Services.AddHostedService<PreviewWorker>();
    builder.Services.AddHostedService<EditorAiFileTextWorker>();
}

builder.Services.Configure<LectioOptions>(builder.Configuration.GetSection(LectioOptions.SectionName));
builder.Services.AddHttpClient<LectioCollectorClient>((sp, client) =>
{
    var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LectioOptions>>().Value;
    var baseUrl = string.IsNullOrWhiteSpace(opts.BaseUrl)
        ? "https://lc.mags.dk/api/"
        : opts.BaseUrl.TrimEnd('/') + "/";
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddScoped<ILectioMembershipSync>(sp => sp.GetRequiredService<LectioCollectorClient>());
builder.Services.AddHttpClient("auth-admin", client =>
{
    client.Timeout = TimeSpan.FromSeconds(45);
});
builder.Services.Configure<AzureGraphOptions>(builder.Configuration.GetSection(AzureGraphOptions.SectionName));
builder.Services.AddHttpClient("azure-graph", client =>
{
    client.Timeout = TimeSpan.FromSeconds(45);
}).RemoveAllLoggers();
builder.Services.AddSingleton<AzureGraphCalendarClient>();

builder.Services.Configure<OpenAiOptions>(builder.Configuration.GetSection(OpenAiOptions.SectionName));
builder.Services.AddHttpClient("openai", (sp, client) =>
{
    var opts = sp.GetRequiredService<IOptions<OpenAiOptions>>().Value;
    var baseUrl = string.IsNullOrWhiteSpace(opts.BaseUrl)
        ? "https://api.openai.com/v1/"
        : opts.BaseUrl.TrimEnd('/') + "/";
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(90);
});
builder.Services.AddSingleton<OpenAiEditorClient>();
builder.Services.AddSingleton<OpenAiEmojiAnalysisClient>();
builder.Services.AddHttpClient(NotebookCoverGenerator.ClientName, (sp, client) =>
{
    var settings = sp.GetRequiredService<IOptions<OpenAiOptions>>().Value;
    client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(settings.BaseUrl)
        ? "https://api.openai.com/v1/" : settings.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(105);
    client.MaxResponseContentBufferSize = 8 * 1024 * 1024;
}).RemoveAllLoggers();
builder.Services.AddSingleton<INotebookCoverGenerator, NotebookCoverGenerator>();
builder.Services.AddScoped<NotebookCoverArtwork>();
builder.Services.AddRateLimiter(options =>
    options.AddPolicy(NotebookCoverGenerator.RateLimitPolicy, NotebookCoverGenerator.LimitRequests));
builder.Services.AddHttpClient("openai-editor", (sp, client) =>
{
    var opts = sp.GetRequiredService<IOptions<OpenAiOptions>>().Value;
    client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(opts.BaseUrl) ? "https://api.openai.com/v1/" : opts.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = Timeout.InfiniteTimeSpan;
});
builder.Services.AddScoped<EditorAiRunStore>();
builder.Services.AddSingleton<EditorAiResponseStream>();
builder.Services.AddScoped<NotionAiProjectionClient>();
builder.Services.AddScoped<EditorAiContextIndexer>();
builder.Services.AddScoped<IEditorAiContextService, EditorAiContextService>();
if (!builder.Configuration.GetValue<bool>("PreviewWorker:Only"))
{
    builder.Services.AddScoped<Mercantec.Tech.Api.Integrations.GitHub.ProjectGitService>();
    builder.Services.AddScoped<Mercantec.Tech.Api.Learning.ProjectAccess>();
    builder.Services.AddHostedService<Mercantec.Tech.Api.Integrations.GitHub.ProjectGitWorker>();
    builder.Services.AddHostedService<DeploymentWorker>();
    builder.Services.AddHostedService<Mercantec.Tech.Api.Learning.ProjectVideoRewardWorker>();
    builder.Services.AddHostedService<Mercantec.Tech.Api.Learning.ProjectQuestBackfill>();
    builder.Services.AddHostedService<Mercantec.Tech.Api.Learning.ProjectLogbookWorker>();
    builder.Services.AddHostedService<EditorAiRunWorker>();
    builder.Services.AddHostedService<EditorAiContextIndexWorker>();
}
builder.Services.AddScoped<MembershipClaimService>();
builder.Services.AddScoped<Mercantec.Tech.Api.Students.StudentDirectoryService>();

builder.Services.Configure<ObjectStorageOptions>(builder.Configuration.GetSection(ObjectStorageOptions.SectionName));
builder.Services.AddSingleton(_ => CharacterOriginalCatalog.Load());
builder.Services.AddSingleton<IObjectStorage>(sp =>
{
    var opts = sp.GetRequiredService<IOptions<ObjectStorageOptions>>().Value;
    return opts.IsConfigured ? new S3ObjectStorage(sp.GetRequiredService<IOptions<ObjectStorageOptions>>()) : new DisabledObjectStorage();
});

var connectionString =
    builder.Configuration.GetConnectionString("Default")
    ?? builder.Configuration["CONNECTION_STRING"]
    ?? "";

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Missing ConnectionStrings:Default or CONNECTION_STRING (use Host=mercantec-tech-db in Docker).");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

// Azure Graph: understøt både Azure__* (compose) og flade AZURE_* env-navne
var azure = builder.Configuration.GetSection(AzureGraphOptions.SectionName);
if (string.IsNullOrWhiteSpace(azure["TenantId"]))
    builder.Configuration["Azure:TenantId"] = builder.Configuration["AZURE_TENANT_ID"];
if (string.IsNullOrWhiteSpace(azure["ClientId"]))
    builder.Configuration["Azure:ClientId"] = builder.Configuration["AZURE_CLIENT_ID"];
if (string.IsNullOrWhiteSpace(azure["ClientSecret"]))
    builder.Configuration["Azure:ClientSecret"] = builder.Configuration["AZURE_CLIENT_SECRET"];
if (string.IsNullOrWhiteSpace(azure["TeacherUpnMap"]) && !string.IsNullOrWhiteSpace(builder.Configuration["AZURE_TEACHER_UPN_MAP"]))
    builder.Configuration["Azure:TeacherUpnMap"] = builder.Configuration["AZURE_TEACHER_UPN_MAP"];
if (azure["CalendarWriteTargets"] is null && builder.Configuration["AZURE_CALENDAR_WRITE_TARGETS"] is { } calendarWriteTargets)
    builder.Configuration["Azure:CalendarWriteTargets"] = calendarWriteTargets;
if (string.IsNullOrWhiteSpace(azure["CalendarLupOrigin"]) && builder.Configuration["LUP_PUBLIC_ORIGIN"] is { } lupPublicOrigin)
    builder.Configuration["Azure:CalendarLupOrigin"] = lupPublicOrigin;

// OpenAI: understøt både OpenAI__* (compose) og flade OPENAI_* env-navne
var openAi = builder.Configuration.GetSection(OpenAiOptions.SectionName);
if (string.IsNullOrWhiteSpace(openAi["ApiKey"]))
{
    var apiKey = builder.Configuration["OPENAI_API_KEY"];
    builder.Configuration["OpenAI:ApiKey"] = string.IsNullOrWhiteSpace(apiKey)
        ? builder.Configuration["OPENAI_API"]
        : apiKey;
}
if (string.IsNullOrWhiteSpace(openAi["Model"]) && !string.IsNullOrWhiteSpace(builder.Configuration["OPENAI_MODEL"]))
    builder.Configuration["OpenAI:Model"] = builder.Configuration["OPENAI_MODEL"];
foreach (var (property, variable) in new[] {
    ("EditorModel", "OPENAI_EDITOR_MODEL"), ("EditorReasoningEffort", "OPENAI_EDITOR_REASONING_EFFORT"),
    ("EditorResponseTokens", "OPENAI_EDITOR_RESPONSE_TOKENS"), ("EditorRunTokens", "OPENAI_EDITOR_RUN_TOKENS"),
    ("EditorRunMinutes", "OPENAI_EDITOR_RUN_MINUTES"), ("EditorMaxBatches", "OPENAI_EDITOR_MAX_BATCHES"),
    ("EditorRetentionDays", "OPENAI_EDITOR_RETENTION_DAYS"), ("EditorWorkerConcurrency", "OPENAI_EDITOR_WORKER_CONCURRENCY") })
    if (string.IsNullOrWhiteSpace(openAi[property]) && !string.IsNullOrWhiteSpace(builder.Configuration[variable]))
        builder.Configuration["OpenAI:" + property] = builder.Configuration[variable];

var authIssuer = builder.Configuration["AUTH_ISSUER"]
    ?? "https://auth.mercantec.tech";
var authAudience = builder.Configuration["AUTH_AUDIENCE"]
    ?? "mercantec-apps";

var samspilOrigin = builder.Configuration["SAMSPIL_ORIGIN"] is { Length: > 0 } configuredOrigin
    ? configuredOrigin : builder.Configuration["Samspil:Origin"];
builder.Services.AddHttpClient<SamspilClient>(client => SamspilClient.Configure(client, samspilOrigin))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    .RemoveAllLoggers();
builder.Services.AddScoped<GitHubProfileSources>();
builder.Services.AddGitHubClassroom();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<MaalpindeClient>(client =>
{
    client.BaseAddress = new Uri("https://maalpinde.lup.dk/api/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddRateLimiter(options => options.AddPolicy(Mercantec.Tech.Api.Controllers.PracticalQuestionsController.WriteRateLimit, context =>
    RateLimitPartition.GetFixedWindowLimiter(Mercantec.Tech.Api.Auth.UserClaims.GetSub(context.User) ?? Guid.Empty,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) })));

builder.Services.AddRateLimiter(options => options.AddPolicy("github-profile-sync", context =>
    RateLimitPartition.GetFixedWindowLimiter(Mercantec.Tech.Api.Auth.UserClaims.GetSub(context.User) ?? Guid.Empty,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) })));
builder.Services.AddHttpClient(GitHubProfileSources.AuthClient, client =>
{
    client.BaseAddress = new Uri(authIssuer.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(6);
    client.MaxResponseContentBufferSize = 512 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
  .RemoveAllLoggers();
builder.Services.AddHttpClient(GitHubProfileSources.PublicClient, client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("LUP-GitHub-Profile/1.0");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    client.Timeout = TimeSpan.FromSeconds(6);
    client.MaxResponseContentBufferSize = 128 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
  .RemoveAllLoggers();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = authIssuer;
        options.Audience = authAudience;
        options.RequireHttpsMetadata = true;
        options.MapInboundClaims = false;
        options.MetadataAddress = $"{authIssuer.TrimEnd('/')}/.well-known/openid-configuration";
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = authIssuer,
            ValidateAudience = true,
            ValidAudience = authAudience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            NameClaimType = "sub",
            RoleClaimType = "role",
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            OnChallenge = context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                if (context.Request.Path.StartsWithSegments("/api/mcp") && NotionMcpEndpoints.ResourceMetadataUrl(builder.Configuration) is { } metadata)
                    context.Response.Headers.WWWAuthenticate = $"Bearer resource_metadata=\"{metadata}\"";
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsync("""{"error":"unauthorized"}""");
            },
            OnForbidden = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsync("""{"error":"forbidden"}""");
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddExtensionUpload(builder.Configuration);

var corsOrigins = builder.Configuration["Cors:SpaOrigins"]?
    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy("Spa", policy =>
    {
        policy.WithExposedHeaders(Mercantec.Tech.Contracts.LectioTeacherSite.Header);
        if (corsOrigins.Length > 0)
        {
            policy.WithOrigins(corsOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
        else
        {
            policy.AllowAnyOrigin()
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    });
});

var app = builder.Build();

var editorAiOptions = app.Services.GetRequiredService<IOptions<OpenAiOptions>>().Value;
var editorAiModel = string.IsNullOrWhiteSpace(editorAiOptions.EditorModel) ? "gpt-6.1-sol" : editorAiOptions.EditorModel.Trim();
var editorAiModelLabel = editorAiModel.Length <= 80 && editorAiModel.StartsWith("gpt-", StringComparison.Ordinal)
    && editorAiModel.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.')
        ? editorAiModel : "custom";
app.Logger.LogInformation("Editor AI configuration: configured={Configured}; model={Model}",
    editorAiOptions.IsConfigured, editorAiModelLabel);
var outlookOptions = app.Services.GetRequiredService<IOptions<AzureGraphOptions>>().Value;
app.Logger.LogInformation("Outlook calendar configuration: configured={Configured}", outlookOptions.IsConfigured);

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DatabaseStartup.InitializeAsync(db, builder.Configuration.GetValue<bool>("PreviewWorker:Only"),
        app.Logger, app.Lifetime.ApplicationStopping);
    if (!builder.Configuration.GetValue<bool>("PreviewWorker:Only"))
        app.Logger.LogInformation("CTF startup after migrations. Enabled={Enabled}, LabsConfigured={LabsConfigured}",
            ctfEnabled, ctfEnabled && app.Services.GetRequiredService<CtfLabRunner>().Configured);
}

app.UseForwardedHeaders();
app.UseCors("Spa");
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15), KeepAliveTimeout = TimeSpan.FromSeconds(30) });
app.UseAuthentication();
app.UseAuthorization();
if (!ctfEnabled)
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/api/ctf"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        await next();
    });
}
app.UseRateLimiter();
if (!builder.Configuration.GetValue<bool>("PreviewWorker:Only"))
{
    app.MapGet("/api/ctf-status", () => Results.Ok(ctfEnabled)).RequireAuthorization();
    app.MapControllers();
    app.MapNotionMcp();
}

app.Run();
