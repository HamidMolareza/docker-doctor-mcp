using DockerDoctor.Infrastructure.Extensions;
using DockerDoctor.Mcp.Logging;
using DockerDoctor.Mcp.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var startupPhase = "bootstrap";
BootstrapLogWriter? bootstrapLogger = null;

try
{
    var builder = Host.CreateApplicationBuilder(args);
    var logOptions = DockerDoctorLogOptions.FromConfiguration(builder.Configuration);
    bootstrapLogger = new BootstrapLogWriter(logOptions);

    bootstrapLogger.WriteLifecycle(
        "builder_created",
        new
        {
            args,
            current_directory = Environment.CurrentDirectory,
            audit_log_path = logOptions.AuditLogPath,
            error_log_path = logOptions.ErrorLogPath,
        });

    startupPhase = "configure_services";
    builder.Services.AddSingleton(logOptions);
    builder.Services.AddSingleton<AuditLogWriter>();
    builder.Services.AddSingleton(bootstrapLogger);
    builder.Logging.ClearProviders();

    if (logOptions.DebugMode)
    {
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
    }

    if (!string.IsNullOrWhiteSpace(logOptions.ErrorLogPath))
    {
        builder.Logging.AddProvider(new ErrorFileLoggerProvider(
            logOptions.ErrorLogPath,
            logOptions.DebugMode ? LogLevel.Debug : LogLevel.Warning));
    }

    builder.Services.AddDockerDoctorInfrastructure();
    builder.Services.AddSingleton<SecretRedactionMiddleware>();
    builder.Services.AddSingleton<DockerDoctorResponseFactory>();

    bootstrapLogger.WriteLifecycle("services_registered");

    startupPhase = "register_mcp";
    builder.Services
        .AddMcpServer()
        .WithStdioServerTransport()
        .WithToolsFromAssembly(typeof(Program).Assembly);

    bootstrapLogger.WriteLifecycle("mcp_registered", new { transport = "stdio" });

    startupPhase = "build_host";
    var app = builder.Build();
    var startupLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("DockerDoctor.Startup");
    var auditLogWriter = app.Services.GetRequiredService<AuditLogWriter>();

    AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
    {
        if (eventArgs.ExceptionObject is Exception ex)
        {
            startupLogger.LogCritical(ex, "Unhandled application exception. Terminating={IsTerminating}", eventArgs.IsTerminating);
        }
        else
        {
            startupLogger.LogCritical("Unhandled application exception. Terminating={IsTerminating}", eventArgs.IsTerminating);
        }
    };

    TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
    {
        startupLogger.LogError(eventArgs.Exception, "Unobserved task exception");
        eventArgs.SetObserved();
    };

    bootstrapLogger.WriteLifecycle("host_built");
    auditLogWriter.WriteLifecycle(
        "server_start",
        new
        {
            audit_log_path = logOptions.AuditLogPath,
            error_log_path = logOptions.ErrorLogPath,
            debug_mode = logOptions.DebugMode,
        });

    if (logOptions.DebugMode)
    {
        startupLogger.LogDebug(
            "Docker Doctor debug mode enabled. AuditLogPath={AuditLogPath}, ErrorLogPath={ErrorLogPath}",
            logOptions.AuditLogPath,
            logOptions.ErrorLogPath);
    }

    startupPhase = "run_host";
    bootstrapLogger.WriteLifecycle("run_starting");
    await app.RunAsync();
    bootstrapLogger.WriteLifecycle("run_completed");
}
catch (Exception ex)
{
    bootstrapLogger?.WriteFailure(startupPhase, ex);
    throw;
}
