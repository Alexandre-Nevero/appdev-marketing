namespace RoughCut.Web.Jobs;

// FRD §5.3 single-instance guard: an exclusive lock file in private storage.
// While one copy of the app holds it, a second copy does not run jobs.
public sealed class InstanceLock : IDisposable
{
    readonly FileStream file;

    InstanceLock(FileStream file) => this.file = file;

    public static InstanceLock? TryAcquire(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new InstanceLock(new FileStream(Path.Combine(folder, "worker.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException)
        {
            return null;   // another copy holds it
        }
    }

    public void Dispose() => file.Dispose();
}
