using Microsoft.Extensions.Configuration;

namespace DockerDoctor.Mcp.Logging;

public sealed class DockerDoctorLogOptions
{
    public const string AuditLogPathEnvVar = "DOCKER_DOCTOR_AUDIT_LOG_PATH";
    public const string ErrorLogPathEnvVar = "DOCKER_DOCTOR_ERROR_LOG_PATH";
    public const string DebugModeEnvVar = "DOCKER_DOCTOR_DEBUG";

    public string? AuditLogPath { get; set; }

    public string? ErrorLogPath { get; set; }

    public bool DebugMode { get; set; }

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
            DebugMode = ParseBool(
                Environment.GetEnvironmentVariable(DebugModeEnvVar),
                section["DebugMode"]),
        };
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static bool ParseBool(params string?[] values)
    {
        var raw = values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "1" or "true" or "yes" or "on" => true,
            _ => false,
        };
    }
}
