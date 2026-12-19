using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using RoughCut.Web.Models;

namespace RoughCut.Web.Hosting;

// Keeps a sleeping cloud database from turning into an error page. Two pieces around authentication:
//  - UseDatabaseSleepCatcher, before it: a database that paused again after a quiet spell refuses the next
//    request with a "resuming" error (DatabaseWake.IsResuming); that request has already started waking it, so
//    the visitor gets the waking page, which reloads itself, instead of an error.
//  - UseDatabaseGate, after authorization: a request that needs the database, and is allowed to make it, waits
//    briefly for DatabaseReadiness and otherwise gets the waking page. Endpoints marked [WithoutDatabase] pass
//    untouched, and a refused anonymous request never gets this far, so crawlers do not wake the database.
public static class DatabaseGate
{
    // Long enough for an awake database to finish its start-up check, short enough to answer a visitor quickly.
    static readonly TimeSpan QuickWait = TimeSpan.FromSeconds(3);

    // isPaused: which errors mean "the database is paused"; DatabaseWake.IsResuming unless a test says otherwise.
    public static IApplicationBuilder UseDatabaseSleepCatcher(this IApplicationBuilder app, Func<Exception, bool>? isPaused = null) =>
        app.Use(async (context, next) =>
        {
            try
            {
                await next(context);
            }
            catch (Exception error) when ((isPaused ?? DatabaseWake.IsResuming)(error) && !context.Response.HasStarted)
            {
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseGate")
                    .LogInformation("The database was paused; this request woke it and got the waking page.");
                context.Response.Clear();
                await WriteWakingPageAsync(context, DatabaseState.Waking);
            }
        });

    public static IApplicationBuilder UseDatabaseGate(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.GetEndpoint() is { } endpoint && endpoint.Metadata.GetMetadata<WithoutDatabaseAttribute>() is null)
            {
                var readiness = context.RequestServices.GetRequiredService<DatabaseReadiness>();
                // An anonymous form post (sign-in) without a valid antiforgery token is a cross-site request: it must
                // not wake the database. MVC refuses it with 400 before the action runs. Signed-in requests skip this:
                // the owner's cookie never travels on a cross-site post, and their uploads are not read here.
                if (!readiness.IsReady
                    && context.User.Identity?.IsAuthenticated != true
                    && endpoint.Metadata.GetMetadata<ValidateAntiForgeryTokenAttribute>() is not null
                    && !await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context))
                {
                    await next(context);
                    return;
                }
                if (!readiness.IsReady && !await readiness.WaitReadyAsync(QuickWait, context.RequestAborted))
                {
                    await WriteWakingPageAsync(context, readiness.State);
                    return;
                }
            }
            await next(context);
        });

    // 503 with Retry-After: the page is temporary, and nothing caches it.
    static Task WriteWakingPageAsync(HttpContext context, DatabaseState state)
    {
        var request = context.Request;
        var reload = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);
        var unavailable = state == DatabaseState.Unavailable;
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = unavailable ? "60" : "10";
        context.Response.Headers.CacheControl = "no-store";

        var model = new WakingViewModel
        {
            Unavailable = unavailable,
            // A form post cannot be repeated by reloading, so it offers the page the visitor came from instead.
            ReloadSeconds = reload ? (unavailable ? 60 : 10) : null,
            RetryHref = reload ? request.PathBase + request.Path + request.QueryString : LocalReferrer(request) ?? "/",
        };
        var services = context.RequestServices;
        var result = new ViewResult
        {
            ViewName = "~/Views/Shared/Waking.cshtml",
            StatusCode = StatusCodes.Status503ServiceUnavailable,
            ViewData = new ViewDataDictionary<WakingViewModel>(
                services.GetRequiredService<IModelMetadataProvider>(), new ModelStateDictionary()) { Model = model },
        };
        return result.ExecuteResultAsync(new ActionContext(context, context.GetRouteData(), new ActionDescriptor()));
    }

    // Only a same-site page: an address from another site is never offered as a link.
    static string? LocalReferrer(HttpRequest request) =>
        Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out var referrer)
        && string.Equals(referrer.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase)
            ? referrer.PathAndQuery
            : null;
}
