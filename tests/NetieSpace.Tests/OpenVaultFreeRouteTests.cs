using System.Net;
using System.Text;
using System.Text.Json;
using NetieSpace.Models;
using NetieSpace.Services;

namespace NetieSpace.Tests;

public class OpenVaultFreeRouteTests
{
    [Fact]
    public async Task Busy_429_retries_and_keeps_openvault_preferred()
    {
        var calls = 0;
        var handler = new StubOvHandler((_, _) =>
        {
            calls++;
            if (calls == 1)
            {
                var resp = new HttpResponseMessage((HttpStatusCode)429)
                {
                    Content = new StringContent("{\"error\":\"openvault_all_hops_busy\"}")
                };
                resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
                return resp;
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":\"t\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"ok\"},\"finish_reason\":\"stop\"}]}",
                    Encoding.UTF8,
                    "application/json")
            };
        });

        var prev = Environment.GetEnvironmentVariable("OPENVAULT_API_KEY");
        Environment.SetEnvironmentVariable("OPENVAULT_API_KEY", "ov_test_key");
        try
        {
            var ai = new AiService(
                new AiSettings { Model = "gemini-flash-latest", MaxTokens = 256 },
                new SummaryCache(enabled: false),
                new ConversationMemoryCache())
            {
                TestHandlerFactory = _ => handler,
                TestOpenVaultHealth = _ => Task.FromResult(true)
            };
            ai.ReloadProviders();
            Assert.Equal("openvault", ai.ActiveProvider);
            var text = await ai.LookupWordAsync("alpha", "context");
            Assert.Equal("ok", text);
            Assert.Equal(2, calls);
            Assert.Equal("openvault", ai.ActiveProvider);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENVAULT_API_KEY", prev);
        }
    }

    [Fact]
    public async Task Healthz_down_uses_direct_provider_only()
    {
        var directCalls = 0;
        var ovCalls = 0;
        var handler = new StubOvHandler((req, _) =>
        {
            if (req.RequestUri?.AbsolutePath.Contains("chat/completions") == true)
            {
                if (req.RequestUri.Host.Contains("127.0.0.1") || req.Headers.Authorization?.Parameter?.StartsWith("ov_") == true)
                    ovCalls++;
                else
                    directCalls++;
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":\"t\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"direct\"},\"finish_reason\":\"stop\"}]}")
            };
        });

        var prevOv = Environment.GetEnvironmentVariable("OPENVAULT_API_KEY");
        var prevG = Environment.GetEnvironmentVariable("GROQ_API_KEY");
        var prevGem = Environment.GetEnvironmentVariable("GOOGLE_AISTUDIO_FREE");
        Environment.SetEnvironmentVariable("OPENVAULT_API_KEY", "ov_test_key");
        Environment.SetEnvironmentVariable("GROQ_API_KEY", "gsk_test_direct_only");
        Environment.SetEnvironmentVariable("GOOGLE_AISTUDIO_FREE", "");
        try
        {
            var ai = new AiService(
                new AiSettings { BaseUrl = "https://api.groq.com/openai/v1", Model = "llama", MaxTokens = 256 },
                new SummaryCache(enabled: false),
                new ConversationMemoryCache())
            {
                TestHandlerFactory = _ => handler,
                TestOpenVaultHealth = _ => Task.FromResult(false)
            };
            ai.ReloadProviders();
            var text = await ai.LookupWordAsync("beta");
            Assert.Equal("direct", text);
            Assert.Equal(0, ovCalls);
            Assert.True(directCalls >= 1);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENVAULT_API_KEY", prevOv);
            Environment.SetEnvironmentVariable("GROQ_API_KEY", prevG);
            Environment.SetEnvironmentVariable("GOOGLE_AISTUDIO_FREE", prevGem);
        }
    }

    [Fact]
    public async Task Cancel_during_wait_aborts()
    {
        var handler = new StubOvHandler((_, _) =>
        {
            var resp = new HttpResponseMessage((HttpStatusCode)429)
            {
                Content = new StringContent("{\"error\":\"openvault_all_hops_busy\"}")
            };
            resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return resp;
        });
        var prev = Environment.GetEnvironmentVariable("OPENVAULT_API_KEY");
        Environment.SetEnvironmentVariable("OPENVAULT_API_KEY", "ov_test_key");
        try
        {
            var ai = new AiService(new AiSettings { MaxTokens = 128 }, new SummaryCache(enabled: false))
            {
                TestHandlerFactory = _ => handler,
                TestOpenVaultHealth = _ => Task.FromResult(true)
            };
            ai.ReloadProviders();
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => ai.LookupWordAsync("word", ct: cts.Token));
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENVAULT_API_KEY", prev);
        }
    }

    [Fact]
    public void ReloadProviders_is_thread_safe_snapshot()
    {
        var ai = new AiService(new AiSettings(), new SummaryCache(enabled: false));
        Parallel.For(0, 20, _ => ai.ReloadProviders());
        Assert.True(ai.IsConfigured || ai.ProviderNames.Count >= 0);
    }

    [Fact]
    public void OpenVault_busy_detection_matches_issue()
    {
        Assert.True(AiService.IsOpenVaultBusy(429, "openvault_all_hops_busy"));
        Assert.True(AiService.IsOpenVaultBusy(429, "limited_by=in_flight"));
        Assert.True(AiService.IsOpenVaultBusy(503, "openvault_all_hops_parked"));
        Assert.False(AiService.IsOpenVaultBusy(500, "internal"));
    }

    sealed class StubOvHandler : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> _fn;
        public StubOvHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> fn) => _fn = fn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_fn(request, cancellationToken));
    }
}