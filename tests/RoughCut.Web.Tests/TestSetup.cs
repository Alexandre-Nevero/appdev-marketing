// NUnit settings for the whole suite (ADR-0003: NUnit and Moq, as the course requires).
// A fresh fixture instance per test, so instance fields (test databases, apps, temporary folders) are never
// shared between tests and are released by the fixture's Dispose after each one. Fixtures run in parallel;
// the tests inside one fixture run one after another.
[assembly: FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[assembly: Parallelizable(ParallelScope.Fixtures)]
