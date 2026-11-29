using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using OmniSharp.Extensions.LanguageServer.Protocol.Window;
using PDML.Compiler;
using PDML.Compiler.Common;
using PDML.Compiler.Diagnostics.Abstractions;
using PDML.Compiler.Lexing;
using PDML.Compiler.Parsing.Nodes;
using PDML.Plugin.LSP.Diagnostics;

namespace PDML.Plugin.LSP.Services;

public sealed class CompilationService
{
    private readonly IWindowLanguageServer _logger;
    private readonly ILanguageServerFacade _server;
    private readonly DocumentStoreService _documentStoreService;
    private readonly LspDiagnosticService _diagnosticService;

    private readonly Lock _compilationLock = new Lock();

    public CompilationService(
        IWindowLanguageServer logger,
        ILanguageServerFacade server,
        DocumentStoreService documentStoreService
    )
    {
        _logger = logger;
        _server = server;
        _documentStoreService = documentStoreService;
        _diagnosticService = new LspDiagnosticService();

        _logger.LogInfo("Compilation service created");
    }

    internal void NextCompilation()
    {
        lock (_compilationLock)
        {
            SourceFile[] openFiles = _documentStoreService.ReadAll();
            WorkspaceProject[] projects = WorkspaceProjects.Discover(FindWorkspaceRoots(), message => _logger.LogError(message));
            Dictionary<WorkspaceProject, Compilation> compilations = new Dictionary<WorkspaceProject, Compilation>();
            foreach (WorkspaceProject project in projects)
            {
                SourceFile[] sources = WorkspaceProjects.ReadSources(project, projects, openFiles, message => _logger.LogError(message));
                compilations[project] = sources.Length == 0
                    ? Compilation.Empty(_diagnosticService.CreateDiagnosticBag())
                    : CompilerService.CompileEntryPoints(_diagnosticService, project.Root, sources);
            }

            foreach (SourceFile file in openFiles)
            {
                DocumentUri document = DocumentUri.FromFileSystemPath(file.FilePath);
                WorkspaceProject? owner = WorkspaceProjects.FindOwner(projects, file.FilePath);
                IEnumerable<Diagnostic> diagnostics = owner is not null && compilations.TryGetValue(owner, out Compilation? compilation)
                    ? ((LspDiagnosticBag)compilation.Diagnostics).Where(diagnostic => diagnostic.Document == document)
                    : [];
                _server.TextDocument.PublishDiagnostics(new PublishDiagnosticsParams
                {
                    Diagnostics = new Container<Diagnostic>(diagnostics),
                    Uri = document
                });
            }
        }
    }

    internal IReadOnlyList<Token> Tokenize(SourceFile sourceFile, out DiagnosticBag diagnostics)
        => CompilerService.Tokenize(_diagnosticService, sourceFile, out diagnostics);

    internal Module? ParseModule(SourceFile sourceFile, out DiagnosticBag diagnostics)
        => CompilerService.ParseModule(_diagnosticService, sourceFile, out diagnostics);

    internal IEnumerable<string> FindWorkspaceRoots()
    {
        Container<WorkspaceFolder>? folders = _server.ClientSettings.WorkspaceFolders;
        if (folders is not null && folders.Any())
        {
            return folders.Select(folder => folder.Uri.GetFileSystemPath()).ToArray();
        }

        string? root = _server.ClientSettings.RootUri?.GetFileSystemPath() ?? _server.ClientSettings.RootPath;
        return root is null ? [] : [root];
    }
}