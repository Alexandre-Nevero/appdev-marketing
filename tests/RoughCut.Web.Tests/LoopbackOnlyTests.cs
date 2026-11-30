using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace RoughCut.Web.Tests;

// FRD §5.3: owner-local operation on loopback only; no public or LAN access.
// Uses the sign-in page because it is the one page anyone may open; Projects itself needs sign-in.
public sealed class LoopbackOnlyTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    public async Task Requests_from_this_computer_are_served(string ip)
    {
        var response = await From(ip).GetAsync("/Account/SignIn");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("192.168.1.20")]
    [InlineData("10.0.0.5")]
    [InlineData("203.0.113.7")]
    [InlineData("fe80::1")]
    public async Task Requests_from_another_machine_are_refused(string ip)
    {
        var response = await From(ip).GetAsync("/Account/SignIn");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("192.168.1.5:5110")]
    public async Task Requests_naming_a_non_local_host_are_refused(string host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Account/SignIn");
        request.Headers.Host = host;

        var response = await From("127.0.0.1").SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("localhost:5110")]
    [InlineData("127.0.0.1:5110")]
    [InlineData("[::1]:5110")]
    public async Task Local_host_names_are_accepted(string host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Account/SignIn");
        request.Headers.Host = host;

        var response = await From("127.0.0.1").SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The in-memory test server has no real network connection, so this pretends the
    // request came from the given IP address before the app sees it.
    HttpClient From(string ip) => factory.WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Test");
        b.ConfigureServices(s => s.AddSingleton<IStartupFilter>(new RemoteAddress(IPAddress.Parse(ip))));
    }).CreateClient(new() { AllowAutoRedirect = false });

    sealed class RemoteAddress(IPAddress ip) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext context, RequestDelegate call) =>
            {
                context.Connection.RemoteIpAddress = ip;
                return call(context);
            });
            next(app);
        };
    }
}
