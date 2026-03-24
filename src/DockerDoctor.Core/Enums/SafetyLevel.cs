namespace DockerDoctor.Core.Enums;

/// <summary>
/// Safety classification for MCP tool operations.
/// </summary>
public enum SafetyLevel
{
    ReadOnly,
    Mutating,
    Destructive
}
