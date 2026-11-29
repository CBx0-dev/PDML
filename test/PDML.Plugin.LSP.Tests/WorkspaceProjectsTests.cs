using PDML.Compiler;
using PDML.Compiler.Common;
using PDML.Compiler.Diagnostics;
using PDML.Plugin.LSP.Services;

namespace PDML.Plugin.LSP.Tests;

public sealed class WorkspaceProjectsTests : IDisposable
{
    private readonly string _workspace = Path.Combine(Path.GetTempPath(), "pdml-lsp-tests-" + Guid.NewGuid());

    public WorkspaceProjectsTests()
    {
        Directory.CreateDirectory(_workspace);
    }

    [Fact]
    public void Discover_MultipleConfigs_UsesEachConfigAndSrcDir()
    {
        string firstConfig = Write("first/pdml.config.json", "{\"srcDir\":\"schema\"}");
        string secondConfig = Write("second/pdml.config.json", "{}");
        string firstFile = Write("first/schema/nested/a.pdml", "type A = {};");
        string secondFile = Write("second/b.pdml", "type B = {};");
        string outsideSrc = Write("first/other.pdml", "type Other = {};");
        List<string> errors = [];

        WorkspaceProject[] projects = WorkspaceProjects.Discover([_workspace], errors.Add);

        Assert.Empty(errors);
        Assert.Equal(2, projects.Length);
        WorkspaceProject first = Assert.Single(projects, project => project.ConfigPath == firstConfig);
        WorkspaceProject second = Assert.Single(projects, project => project.ConfigPath == secondConfig);
        Assert.Equal(Path.Combine(_workspace, "first", "schema"), first.Root);
        Assert.Equal(Path.Combine(_workspace, "second"), second.Root);
        Assert.Equal(first, WorkspaceProjects.FindOwner(projects, firstFile));
        Assert.Equal(second, WorkspaceProjects.FindOwner(projects, secondFile));
        Assert.Null(WorkspaceProjects.FindOwner(projects, outsideSrc));

        SourceFile[] sources = WorkspaceProjects.ReadSources(first, projects, [], errors.Add);
        Assert.Equal(firstFile, Assert.Single(sources).FilePath);
        Compilation compilation = CompilerService.CompileEntryPoints(new DefaultDiagnosticService(), first.Root, sources);
        Assert.False(compilation.HasErrors);
        Assert.Equal(new[] { "nested", "a" }, Assert.Single(compilation.Modules).Identity.Segments);
        Assert.Empty(errors);
    }

    [Fact]
    public void Discover_NoConfig_FallsBackToWorkspaceRoot()
    {
        string file = Write("nested/a.pdml", "type A = {};");
        List<string> errors = [];
        WorkspaceProject project = Assert.Single(WorkspaceProjects.Discover([_workspace], errors.Add));

        Assert.Equal(_workspace, project.Root);
        Assert.Null(project.ConfigPath);
        Assert.Equal(project, WorkspaceProjects.FindOwner([project], file));
        SourceFile[] sources = WorkspaceProjects.ReadSources(project, [project], [], errors.Add);
        Compilation compilation = CompilerService.CompileEntryPoints(new DefaultDiagnosticService(), project.Root, sources);
        Assert.False(compilation.HasErrors);
        Assert.Equal(new[] { "nested", "a" }, Assert.Single(compilation.Modules).Identity.Segments);
        Assert.Empty(errors);
    }

    [Fact]
    public void ReadSources_UsesDeepestOwnerAndOpenDocumentContent()
    {
        Write("pdml.config.json", "{}");
        Write("nested/pdml.config.json", "{}");
        string parentFile = Write("a.pdml", "type Disk = {};");
        string childFile = Write("nested/b.pdml", "type Child = {};");
        string siblingFile = Write("nested-other/c.pdml", "type Sibling = {};");
        string unsavedFile = Path.Combine(_workspace, "new.pdml");
        List<string> errors = [];
        WorkspaceProject[] projects = WorkspaceProjects.Discover([_workspace], errors.Add);
        WorkspaceProject parent = Assert.Single(projects, project => project.Root == _workspace);
        WorkspaceProject child = Assert.Single(projects, project => project.Root == Path.Combine(_workspace, "nested"));
        SourceFile[] openFiles = [SourceFile.Create(parentFile, "type Open = {};"), SourceFile.Create(unsavedFile, "type New = {};")];

        Assert.Equal(child, WorkspaceProjects.FindOwner(projects, childFile));
        Assert.Equal(parent, WorkspaceProjects.FindOwner(projects, siblingFile));
        SourceFile[] parentSources = WorkspaceProjects.ReadSources(parent, projects, openFiles, errors.Add);
        Assert.Equal(3, parentSources.Length);
        Assert.Equal("type Open = {};", Assert.Single(parentSources, source => source.FilePath == parentFile).Content);
        Assert.Contains(parentSources, source => source.FilePath == unsavedFile);
        Assert.DoesNotContain(parentSources, source => source.FilePath == childFile);
        Assert.Equal(childFile, Assert.Single(WorkspaceProjects.ReadSources(child, projects, openFiles, errors.Add)).FilePath);
        Assert.Empty(errors);
    }

    [Fact]
    public void Discover_InvalidConfig_ReportsErrorAndKeepsValidProjects()
    {
        string invalid = Write("bad/pdml.config.json", "{");
        string valid = Write("good/pdml.config.json", "{}");
        List<string> errors = [];

        WorkspaceProject project = Assert.Single(WorkspaceProjects.Discover([_workspace], errors.Add));

        Assert.Equal(valid, project.ConfigPath);
        Assert.Contains(invalid, Assert.Single(errors));
    }

    private string Write(string relativePath, string content)
    {
        string path = Path.Combine(_workspace, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose() => Directory.Delete(_workspace, true);
}