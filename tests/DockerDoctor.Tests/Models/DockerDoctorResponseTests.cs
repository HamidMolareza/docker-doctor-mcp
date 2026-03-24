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
}
