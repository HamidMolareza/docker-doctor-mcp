using System.Reflection;
using Docker.DotNet;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Infrastructure.Docker;
using DockerDoctor.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;

namespace DockerDoctor.Infrastructure.Extensions;

/// <summary>
/// DI registration extensions for the DockerDoctor infrastructure layer.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers Docker access layer, secret redactor, and all domain adapters.
    /// </summary>
    public static IServiceCollection AddDockerDoctorInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<DockerClient>(_ => DockerClientFactory.Create());
        services.AddSingleton<IDockerAccessLayer, DockerAccessLayer>();
        services.AddSingleton<ISecretRedactor, SecretRedactor>();
        services.AddSingleton<ComposeFileParser>();

        services.AddDomainAdapters(typeof(ServiceCollectionExtensions).Assembly);

        return services;
    }

    /// <summary>
    /// Scans the given assembly for <see cref="IDomainAdapter"/> implementations
    /// and registers them as singletons.
    /// </summary>
    public static IServiceCollection AddDomainAdapters(this IServiceCollection services, Assembly assembly)
    {
        var adapterTypes = assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false }
                        && typeof(IDomainAdapter).IsAssignableFrom(t));

        foreach (var type in adapterTypes)
        {
            services.AddSingleton(typeof(IDomainAdapter), type);
        }

        return services;
    }
}
