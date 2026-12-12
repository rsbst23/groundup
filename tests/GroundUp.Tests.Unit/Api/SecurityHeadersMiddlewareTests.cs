using GroundUp.Api.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace GroundUp.Tests.Unit.Api;

/// <summary>Tests for <see cref="SecurityHeadersMiddleware"/> (GU-112).</summary>
public sealed class SecurityHeadersMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_ResponseStarts_SetsReferrerPolicySameOrigin()
    {
        var (context, fireOnStarting) = CreateContext();
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await fireOnStarting();

        Assert.Equal("same-origin", context.Response.Headers["Referrer-Policy"].ToString());
    }

    [Fact]
    public async Task InvokeAsync_NextClearsHeaders_StillSetsReferrerPolicy()
    {
        var (context, fireOnStarting) = CreateContext();
        var middleware = new SecurityHeadersMiddleware(ctx =>
        {
            ctx.Response.Headers.Clear();
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);
        await fireOnStarting();

        Assert.Equal("same-origin", context.Response.Headers["Referrer-Policy"].ToString());
    }

    [Fact]
    public async Task InvokeAsync_Always_CallsNext()
    {
        var (context, _) = CreateContext();
        var called = false;
        var middleware = new SecurityHeadersMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    private static (DefaultHttpContext Context, Func<Task> FireOnStarting) CreateContext()
    {
        var feature = new StartingResponseFeature();
        var features = new FeatureCollection();
        features.Set<IHttpResponseFeature>(feature);
        features.Set<IHttpRequestFeature>(new HttpRequestFeature());
        return (new DefaultHttpContext(features), feature.FireAsync);
    }

    /// <summary>A response feature whose OnStarting callbacks the test fires.</summary>
    private sealed class StartingResponseFeature : IHttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _callbacks = [];

        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = new MemoryStream();
        public bool HasStarted => false;

        public void OnStarting(Func<object, Task> callback, object state) => _callbacks.Add((callback, state));

        public void OnCompleted(Func<object, Task> callback, object state) { }

        public async Task FireAsync()
        {
            for (var i = _callbacks.Count - 1; i >= 0; i--)
            {
                await _callbacks[i].Callback(_callbacks[i].State);
            }
        }
    }
}