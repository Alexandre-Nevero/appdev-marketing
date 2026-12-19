using Microsoft.Extensions.Logging.Abstractions;
using RoughCut.Web.Hosting;

namespace RoughCut.Web.Tests;

// A paused serverless Azure SQL database refuses logins while it resumes; startup waits instead of crashing.
public sealed class DatabaseWakeTests
{
    sealed class ResumingException : Exception;

    static bool IsResuming(Exception ex) => ex is ResumingException;

    [Test]
    public async Task Retries_while_the_database_is_resuming_then_continues()
    {
        // Arrange
        var calls = 0;

        // Act
        await DatabaseWake.WaitAsync(_ =>
        {
            calls++;
            return calls < 3 ? throw new ResumingException() : Task.CompletedTask;
        }, IsResuming, maxAttempts: 5, delay: TimeSpan.Zero, NullLogger.Instance);

        // Assert
        Assert.That(calls, Is.EqualTo(3));
    }

    [Test]
    public void Other_errors_are_not_retried()
    {
        var calls = 0;

        Assert.ThrowsAsync<InvalidOperationException>(() => DatabaseWake.WaitAsync(_ =>
        {
            calls++;
            throw new InvalidOperationException("bad password");
        }, IsResuming, maxAttempts: 5, delay: TimeSpan.Zero, NullLogger.Instance));

        Assert.That(calls, Is.EqualTo(1));
    }

    [Test]
    public void Gives_up_after_the_last_attempt_and_rethrows()
    {
        var calls = 0;

        Assert.ThrowsAsync<ResumingException>(() => DatabaseWake.WaitAsync(_ =>
        {
            calls++;
            throw new ResumingException();
        }, IsResuming, maxAttempts: 4, delay: TimeSpan.Zero, NullLogger.Instance));

        Assert.That(calls, Is.EqualTo(4));
    }

    [Test]
    public void Resuming_error_numbers_include_database_not_available()
    {
        Assert.That(DatabaseWake.IsResumingErrorNumber(40613), Is.True);
        Assert.That(DatabaseWake.IsResumingErrorNumber(18456), Is.False, "login failed is a real error, not a resume");
    }

    [Test]
    public void Plain_exceptions_are_not_treated_as_resuming()
    {
        Assert.That(DatabaseWake.IsResuming(new InvalidOperationException("x", new TimeoutException())), Is.False);
    }
}
