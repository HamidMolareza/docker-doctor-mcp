using System.Reflection;
using DockerDoctor.Infrastructure.Docker;
using FluentAssertions;

namespace DockerDoctor.Tests.Infrastructure;

public sealed class DockerAccessLayerInterpretationTests
{
    [Fact]
    public void InterpretHttpResponse_DetectsInvalidOriginBeforeGeneric404()
    {
        var method = typeof(DockerAccessLayer).GetMethod(
            "InterpretHttpResponse",
            BindingFlags.Static | BindingFlags.NonPublic);

        method.Should().NotBeNull();

        var interpretation = method!.Invoke(null, [404, "Not Found", "Invalid origin: http://localhost:22300", null]);

        interpretation.Should().Be("Application may be rejecting the supplied Origin header or configured base URL.");
    }
}
