using DockerDoctor.Infrastructure.Security;
using Xunit;

namespace DockerDoctor.Tests.Infrastructure;

public class SecretRedactorTests
{
    private readonly SecretRedactor _sut = new();

    [Fact]
    public void Redact_PasswordInEnvVar_IsRedacted()
    {
        var input = "password=SuperSecret123";
        var result = _sut.Redact(input);
        Assert.DoesNotContain("SuperSecret123", result);
        Assert.Contains("REDACTED", result);
    }

    [Fact]
    public void Redact_BearerToken_IsRedacted()
    {
        var input = "Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.test";
        var result = _sut.Redact(input);
        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", result);
        Assert.Contains("REDACTED", result);
    }

    [Fact]
    public void Redact_PostgresUri_IsRedacted()
    {
        var input = "postgres://admin:secret@db:5432/mydb";
        var result = _sut.Redact(input);
        Assert.DoesNotContain("secret", result);
    }

    [Fact]
    public void Redact_SafeString_IsUnchanged()
    {
        var input = "Container app-1 is running on port 8080";
        var result = _sut.Redact(input);
        Assert.Equal(input, result);
    }
}
