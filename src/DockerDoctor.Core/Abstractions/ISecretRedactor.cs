namespace DockerDoctor.Core.Abstractions;

/// <summary>
/// Post-processing pipeline that redacts secrets from tool output
/// before returning to the MCP client.
/// </summary>
public interface ISecretRedactor
{
    string Redact(string input);
}
