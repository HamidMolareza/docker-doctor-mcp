using DockerDoctor.Core.Models;
using Xunit;

namespace DockerDoctor.Tests.Models;

public class DockerDoctorResponseTests
{
    [Fact]
    public void Response_DefaultValues_AreCorrect()
    {
        var response = new DockerDoctorResponse<string>
        {
            Tool = "test_tool",
            Data = "test_data",
        };

        Assert.Equal("1.0", response.SchemaVersion);
        Assert.True(response.Success);
        Assert.True(response.SecretsRedacted);
        Assert.Null(response.Error);
        Assert.Empty(response.Evidence);
        Assert.Empty(response.Suggestions);
    }

    [Fact]
    public void Response_ErrorState_CanBeCreated()
    {
        var response = new DockerDoctorResponse<object>
        {
            Tool = "test_tool",
            Success = false,
            Error = "Something went wrong",
        };

        Assert.False(response.Success);
        Assert.Equal("Something went wrong", response.Error);
        Assert.Null(response.Data);
    }

    [Fact]
    public void CreateSuccess_PopulatesEnvelope()
    {
        var metadata = ResponseMetadata.FromPayload(new { Name = "app" }, durationMs: 42, rawEquivalentTokens: 100);
        var response = DockerDoctorResponse<string>.CreateSuccess(
            "stack_discover",
            "ok",
            ["found stack"],
            ["inspect health next"],
            metadata);

        Assert.True(response.Success);
        Assert.Equal("stack_discover", response.Tool);
        Assert.Equal("ok", response.Data);
        Assert.Equal(["found stack"], response.Evidence);
        Assert.Equal(["inspect health next"], response.Suggestions);
        Assert.NotNull(response.Metadata);
        Assert.Equal(42, response.Metadata!.DurationMs);
    }

    [Fact]
    public void CreateFailure_PopulatesErrorEnvelope()
    {
        var response = DockerDoctorResponse<object>.CreateFailure(
            "stack_validate",
            "Docker daemon unavailable",
            ["socket missing"]);

        Assert.False(response.Success);
        Assert.Equal("Docker daemon unavailable", response.Error);
        Assert.Equal(["socket missing"], response.Evidence);
        Assert.Null(response.Data);
    }

    [Fact]
    public void ResponseMetadata_FromPayload_ComputesTokenSavings()
    {
        var metadata = ResponseMetadata.FromPayload(
            new { Service = "api", Status = "healthy" },
            durationMs: 25,
            rawEquivalentTokens: 80);

        Assert.True(metadata.EstimatedTokens > 0);
        Assert.Equal(80, metadata.RawEquivalentTokens);
        Assert.True(metadata.TokenSavingsPercent > 0);
        Assert.Equal(25, metadata.DurationMs);
    }
}
