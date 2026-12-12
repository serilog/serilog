using Serilog.Sinks.File.Tests.Support;
using Xunit;

namespace Serilog.Sinks.File.Tests;

public class IOErrorsTests
{
    [Fact]
    public void OpeningAnExclusivelyLockedFileIsReportedAsLocked()
    {
        using var tmp = TempFolder.ForCaller();
        var path = tmp.AllocateFilename("txt");
        using var locker = System.IO.File.Open(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

        var ex = Assert.ThrowsAny<IOException>(() =>
            System.IO.File.Open(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read).Dispose());

        Assert.True(IOErrors.IsLockedFile(ex));
    }

    [Fact]
    public void OtherIOFailuresAreNotReportedAsLocked()
    {
        using var tmp = TempFolder.ForCaller();
        var missing = Path.Combine(tmp.Path, "missing", "file.txt");

        var ex = Assert.ThrowsAny<IOException>(() =>
            System.IO.File.Open(missing, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read).Dispose());

        Assert.False(IOErrors.IsLockedFile(ex));
        Assert.False(IOErrors.IsLockedFile(new IOException("Disk full.")));
    }
}
