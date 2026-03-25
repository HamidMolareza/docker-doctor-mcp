using Microsoft.Extensions.Configuration;

namespace DockerDoctor.Mcp.Logging;

public sealed class DockerDoctorLogOptions
{
    public const string AuditLogPathEnvVar = "DOCKER_DOCTOR_AUDIT_LOG_PATH";
    public const string ErrorLogPathEnvVar = "DOCKER_DOCTOR_ERROR_LOG_PATH";

    public string? AuditLogPath { get; set; }

    public string? ErrorLogPath { get; set; }

    public static DockerDoctorLogOptions FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection("DockerDoctor:Logging");

        return new DockerDoctorLogOptions
        {
            AuditLogPath = FirstNonEmpty(
                Environment.GetEnvironmentVariable(AuditLogPathEnvVar),
                section["AuditLogPath"]),
            ErrorLogPath = FirstNonEmpty(
                Environment.GetEnvironmentVariable(ErrorLogPathEnvVar),
                section["ErrorLogPath"]),
        };
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
}
