using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace RoughCut.Web.Tests;

// FRD §5.3: owner-local operation on loopback only; no public or LAN access.
// Uses the sign-in page because it is the one page anyone may open; Projects itself needs sign-in.
public sealed class LoopbackOnlyTests : IDisposable
{
    readonly TestApp factory = new();   // its own temporary storage, never App_Data

    public void Dispose() => factory.Dispose();

    [TestCase("127.0.0.1")]
    [TestCase("::1")]
    [TestCase("::ffff:127.0.0.1")]
    public async Task Requests_from_this_computer_are_served(string ip)
    {
        // Act
        var response = await From(ip).GetAsync("/Account/SignIn");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("192.168.1.20")]
    [TestCase("10.0.0.5")]
    [TestCase("203.0.113.7")]
    [TestCase("fe80::1")]
    public async Task Requests_from_another_machine_are_refused(string ip)
    {
        // Act
        var response = await From(ip).GetAsync("/Account/SignIn");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [TestCase("evil.example")]
    [TestCase("192.168.1.5:5110")]
    public async Task Requests_naming_a_non_local_host_are_refused(string host)
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Account/SignIn");
        request.Headers.Host = host;

        // Act
        var response = await From("127.0.0.1").SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("localhost:5110")]
    [TestCase("127.0.0.1:5110")]
    [TestCase("[::1]:5110")]
    public async Task Local_host_names_are_accepted(string host)
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Account/SignIn");
        request.Headers.Host = host;

        // Act
        var response = await From("127.0.0.1").SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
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
