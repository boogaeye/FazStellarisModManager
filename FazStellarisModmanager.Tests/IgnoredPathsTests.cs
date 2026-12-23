using FazStellarisModmanager.Core.Snapshots;

namespace FazStellarisModmanager.Tests;

public class IgnoredPathsTests
{
    [Theory]
    [InlineData(".git/config")]
    [InlineData("a/.idea/x.xml")]
    [InlineData(@"Tools\.venv\p.py")]
    [InlineData(".gitignore")]
    [InlineData("sub/.gitattributes")]
    [InlineData(".git")] // a git worktree or submodule has a file there, naming a folder on that PC
    public void Dot_folders_and_git_files_are_ignored(string path) => Assert.True(IgnoredPaths.IsIgnored(path));

    [Theory]
    [InlineData("common/a.txt")]
    [InlineData("...MECR_x.txt")] // a real Workshop mod names its script files like this
    [InlineData("common/traits/...MECR_x.txt")]
    [InlineData(".editorconfig")]
    [InlineData("a.b/c.txt")]
    public void Everything_else_counts(string path) => Assert.False(IgnoredPaths.IsIgnored(path));
}
