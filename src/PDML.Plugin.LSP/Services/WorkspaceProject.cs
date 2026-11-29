namespace PDML.Plugin.LSP.Services;

internal sealed record WorkspaceProject
{
    public string Root { get; init; }
    public string? ConfigPath { get; init; }

    public WorkspaceProject(string Root, string? ConfigPath)
    {
        this.Root = Root;
        this.ConfigPath = ConfigPath;
    }
}