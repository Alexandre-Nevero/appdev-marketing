namespace RoughCut.Web.Hosting;

// Marks an endpoint that never reads or writes the database: the public landing and demo pages, the sign-in
// form itself, static files and the health probe. These are served at once, even while a paused cloud database
// is asleep or still waking, and they never wake it (DatabaseGate).
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class WithoutDatabaseAttribute : Attribute;
