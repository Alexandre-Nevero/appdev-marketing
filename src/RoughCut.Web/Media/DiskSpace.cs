namespace RoughCut.Web.Media;

// Free-space guard for import and render (ERR-003, FRD §5.2). Writes stop before the disk drops below the
// reserve, so a full disk never leaves a half-written original or export. The reserve is a setting because
// the FRD leaves the real figure to be measured on the target machine.
public class DiskSpace(long reserveBytes)
{
    public long ReserveBytes => reserveBytes;

    public virtual long FreeBytes(string path) =>
        new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;

    // True when writing `bytes` more still leaves the reserve free.
    public bool HasRoomFor(string path, long bytes) => FreeBytes(path) - bytes >= reserveBytes;
}
