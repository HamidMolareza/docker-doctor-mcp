using System.Reflection;
using System.Net;
using System.Net.Http;
using DockerDoctor.Infrastructure.Docker;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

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

    [Fact]
    public async Task HttpProbeAsync_DoesNotSendOriginHeader_WhenOriginOverrideIsOmitted()
    {
        var handler = new CaptureHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("ok"),
        });
        var sut = new DockerAccessLayer(null!, NullLogger<DockerAccessLayer>.Instance, () => handler);

        var result = await sut.HttpProbeAsync("http://127.0.0.1:22300/api/ping");

        handler.LastRequest.Should().NotBeNull();
        handler.LastRequest!.Headers.Contains("Origin").Should().BeFalse();
        result.RequestHeaders.Should().NotBeNull();
        result.RequestHeaders!.Should().ContainKey("Host");
        result.RequestHeaders.Should().NotContainKey("Origin");
    }

    [Fact]
    public async Task HttpProbeAsync_ReportsExplicitHostAndOriginHeaders_WhenProvided()
    {
        var handler = new CaptureHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("ok"),
        });
        var sut = new DockerAccessLayer(null!, NullLogger<DockerAccessLayer>.Instance, () => handler);

        var result = await sut.HttpProbeAsync(
            "http://127.0.0.1:22300/",
            hostHeader: "192.168.1.44:22300",
            originHeader: "http://192.168.1.44:22300");

        handler.LastRequest.Should().NotBeNull();
        handler.LastRequest!.Headers.Host.Should().Be("192.168.1.44:22300");
        handler.LastRequest.Headers.GetValues("Origin").Should().ContainSingle("http://192.168.1.44:22300");
        result.RequestHeaders.Should().Contain(new KeyValuePair<string, string>("Host", "192.168.1.44:22300"));
        result.RequestHeaders.Should().Contain(new KeyValuePair<string, string>("Origin", "http://192.168.1.44:22300"));
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responseFactory;

        public CaptureHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        {
            _responseFactory = responseFactory;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(_responseFactory(request));
        }
    }
}
