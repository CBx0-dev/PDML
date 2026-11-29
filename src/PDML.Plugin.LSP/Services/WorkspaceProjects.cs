using System.Text.Json;
using PDML.Compiler.Common;

namespace PDML.Plugin.LSP.Services;

internal static class WorkspaceProjects
{
    public static WorkspaceProject[] Discover(IEnumerable<string> workspaceRoots, Action<string> logError)
    {
        List<WorkspaceProject> projects = new List<WorkspaceProject>();
        foreach (string workspaceRoot in workspaceRoots.Distinct())
        {
            if (!Directory.Exists(workspaceRoot))
            {
                continue;
            }

            string[] configs;
            try
            {
                configs = Directory.GetFiles(workspaceRoot, "pdml.config.json", SearchOption.AllDirectories);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logError($"Unable to discover PDML projects in {workspaceRoot}: {exception.Message}");
                continue;
            }

            if (configs.Length == 0)
            {
                projects.Add(new WorkspaceProject(Path.GetFullPath(workspaceRoot), null));
                continue;
            }

            foreach (string config in configs.OrderBy(path => path, StringComparer.Ordinal))
            {
                try
                {
                    using JsonDocument json = JsonDocument.Parse(File.ReadAllText(config));
                    string? srcDir = json.RootElement.TryGetProperty("srcDir", out JsonElement value) && value.ValueKind != JsonValueKind.Null
                        ? value.GetString()
                        : null;
                    string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(config)!, srcDir ?? "."));
                    projects.Add(new WorkspaceProject(root, config));
                }
                catch (Exception exception) when (
                    exception is IOException
                        or UnauthorizedAccessException
                        or JsonException
                        or InvalidOperationException
                        or ArgumentException
                )
                {
                    logError($"Unable to read PDML configuration {config}: {exception.Message}");
                }
            }
        }

        return projects.Distinct().ToArray();
    }

    public static WorkspaceProject? FindOwner(IEnumerable<WorkspaceProject> projects, string filePath)
    {
        return projects
            .Where(project => Contains(project.Root, filePath))
            .OrderByDescending(project => project.Root.Length)
            .FirstOrDefault();
    }

    private static bool Contains(string root, string filePath)
    {
        string relative = Path.GetRelativePath(root, Path.GetFullPath(filePath));
        return !Path.IsPathRooted(relative) && !string.Equals(relative, "..") && !relative.StartsWith(".." + Path.DirectorySeparatorChar);
    }

    public static SourceFile[] ReadSources(WorkspaceProject project, WorkspaceProject[] projects, SourceFile[] openFiles, Action<string> logError)
    {
        Dictionary<string, SourceFile> files = new Dictionary<string, SourceFile>();

        try
        {
            if (Directory.Exists(project.Root))
            {
                foreach (string path in Directory.EnumerateFiles(project.Root, "*.pdml", SearchOption.AllDirectories))
                {
                    if (FindOwner(projects, path) == project)
                    {
                        files[path] = SourceFile.Read(path);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logError($"Unable to read PDML sources in {project.Root}: {exception.Message}");
        }

        foreach (SourceFile file in openFiles)
        {
            if (FindOwner(projects, file.FilePath) == project)
            {
                files[Path.GetFullPath(file.FilePath)] = file;
            }
        }

        return files.Values.ToArray();
    }
}