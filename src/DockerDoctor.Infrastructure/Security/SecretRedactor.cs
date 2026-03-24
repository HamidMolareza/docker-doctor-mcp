using System.Text.RegularExpressions;
using DockerDoctor.Core.Abstractions;

namespace DockerDoctor.Infrastructure.Security;

/// <summary>
/// Default implementation of <see cref="ISecretRedactor"/>.
/// Runs regex-based patterns to strip passwords, tokens, and connection strings
/// from tool output before returning to the MCP client.
/// </summary>
public partial class SecretRedactor : ISecretRedactor
{
    private static readonly Regex[] Patterns =
    [
        PasswordOrTokenPattern(),
        BearerTokenPattern(),
        PostgresUriPattern(),
        MysqlUriPattern(),
        GenericConnectionStringPattern(),
    ];

    public string Redact(string input)
    {
        foreach (var pattern in Patterns)
        {
            input = pattern.Replace(input, match =>
            {
                var key = match.Groups.Count > 1 && match.Groups[1].Success
                    ? match.Groups[1].Value
                    : match.Groups[0].Value[..Math.Min(8, match.Groups[0].Value.Length)];
                return $"{key}=***REDACTED***";
            });
        }

        return input;
    }

    [GeneratedRegex(@"(?i)(password|secret|token|api_key|conn\w*string)\s*[=:]\s*\S+")]
    private static partial Regex PasswordOrTokenPattern();

    [GeneratedRegex(@"(?i)Bearer\s+[A-Za-z0-9\-._~+/]+=*")]
    private static partial Regex BearerTokenPattern();

    [GeneratedRegex(@"postgres://\w+:\S+@")]
    private static partial Regex PostgresUriPattern();

    [GeneratedRegex(@"mysql://\w+:\S+@")]
    private static partial Regex MysqlUriPattern();

    [GeneratedRegex(@"(?i)(ConnectionString)\s*[=:]\s*""[^""]+""")]
    private static partial Regex GenericConnectionStringPattern();
}
