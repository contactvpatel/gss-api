using System.Net;
using System.Text;
using FluentAssertions;
using GSS.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GSS.IntegrationTests.API;

/// <summary>
/// The headers a call to a BAPS service carries besides its credentials: the app's User-Agent (the BAPS API gateway
/// refuses a request without one) and the caller's X-Correlation-Id, so the upstream's logs match ours.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class OutboundHeadersIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    [Fact]
    public async Task MisCall_CarriesTheUserAgentAndTheCallersCorrelationId()
    {
        CapturingHandler mis = new();
        using var host = Factory.WithWebHostBuilder(builder =>
        {
            // A fake primary handler has no connection pool for HttpResilience.NET to configure.
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["HttpResilience:Clients:MisService:Connection:Enabled"] = "false"
            }));
            builder.ConfigureTestServices(services =>
                services.AddHttpClient("MisService").ConfigurePrimaryHttpMessageHandler(() => mis));
        });
        using var client = host.CreateClient();
        string correlationId = Guid.NewGuid().ToString();
        using HttpRequestMessage request = new(HttpMethod.Get, "/api/v1/mis/person-positions");
        request.Headers.Add("X-Correlation-Id", correlationId);

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        mis.Requests.Should().NotBeEmpty().And.AllSatisfy(sent =>
        {
            sent.Headers.GetValues("X-Correlation-Id").Should().Equal(correlationId);
            sent.Headers.UserAgent.ToString().Should().Be("gss-api-dev/Testing");
        });
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"succeeded":true,"data":[]}""", Encoding.UTF8, "application/json")
            });
        }
    }
}
