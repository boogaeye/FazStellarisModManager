using FazStellarisModmanager.Core.IO;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class ExplorerArgumentsTests
{
    [Fact]
    public void A_folder_is_opened()
    {
        using var dir = new TempDir();
        var folder = Directory.CreateDirectory(Path.Combine(dir.Path, "my mod")).FullName;

        Assert.Equal($"\"{folder}\"", ExplorerArguments.For(folder));
        Assert.Equal($"\"{folder}\"", ExplorerArguments.For(folder.Replace('\\', '/') + "/")); // as descriptors spell paths
    }

    [Fact]
    public void A_file_is_shown_selected_in_its_folder()
    {
        using var dir = new TempDir();
        var zip = Path.Combine(dir.Path, "mod.zip");
        File.WriteAllText(zip, "");

        Assert.Equal($"/select,\"{zip}\"", ExplorerArguments.For(zip.Replace('\\', '/')));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("C:/no/such/folder/anywhere")]
    [InlineData("shell:startup")]
    public void Nothing_to_open_gives_null(string path) => Assert.Null(ExplorerArguments.For(path));
}
