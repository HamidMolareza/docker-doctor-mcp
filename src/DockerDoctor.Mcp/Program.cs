using DockerDoctor.Infrastructure.Extensions;
using DockerDoctor.Mcp.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDockerDoctorInfrastructure();
builder.Services.AddSingleton<SecretRedactionMiddleware>();
builder.Services.AddSingleton<DockerDoctorResponseFactory>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly(typeof(Program).Assembly);

var app = builder.Build();

await app.RunAsync();
