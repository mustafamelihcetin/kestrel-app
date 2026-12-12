using Kestrel.Core.Cleanup;

namespace Kestrel.Tests;

public class FileGroupTests
{
    [Fact]
    public void Folder_names_become_readable()
    {
        var zip = FileGroups.Readable("97517306-99c0-4a02-aec4-5cbe805fbeca_photos.zip.eca");
        Assert.EndsWith(": photos.zip", zip);
        Assert.Equal("chrome-devtools-mcp", FileGroups.Readable("chrome-devtools-mcp-7ktuho"));
        Assert.Equal("DockerDesktopUpdates", FileGroups.Readable("DockerDesktopUpdates"));
        Assert.Equal("vscode-stable-user-x64", FileGroups.Readable("vscode-stable-user-x64"));
    }

    [Fact]
    public void Browser_files_are_named_by_browser_and_kind()
    {
        var root = @"C:\Users\a\AppData\Local\Google\Chrome\User Data";
        Assert.StartsWith("Chrome · ", FileGroups.Label(root, root + @"\Default\Code Cache\js\ff3d"));
        Assert.Contains("Profile 1", FileGroups.Label(root, root + @"\Profile 1\Cache\Cache_Data\data_3"));
    }

    [Fact]
    public void Videos_and_zip_copies_need_a_look_installers_do_not()
    {
        var dir = Directory.CreateTempSubdirectory("kestrel-groups").FullName;
        try
        {
            FileInfo Make(string name) { var p = Path.Combine(dir, name); File.WriteAllBytes(p, new byte[1000]); return new FileInfo(p); }
            var old = DateTime.Now.AddDays(-3);
            Assert.False(FileGroups.Judge(new FileGroup("x", dir, [Make("clip.mov")]), DateTime.Now).Safe);
            Assert.False(FileGroups.Judge(new FileGroup(FileGroups.Readable("97517306-99c0-4a02-aec4-5cbe805fbeca_a.zip"), dir, [Make("a.txt")]), DateTime.Now).Safe);
            Assert.True(FileGroups.Judge(new FileGroup("x", dir, [Make("setup.exe")]), DateTime.Now).Safe);
            Directory.SetLastWriteTime(dir, DateTime.Now);
            Assert.False(FileGroups.Judge(new FileGroup("x", dir, [Make("setup2.exe")]) { Subfolder = true }, DateTime.Now).Safe);
        }
        finally { Directory.Delete(dir, true); }
    }
}
