using MediatR;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using OmniSharp.Extensions.LanguageServer.Protocol.Server.Capabilities;
using PDML.Plugin.LSP.Services;

namespace PDML.Plugin.LSP.Handlers;

public sealed class TextDocumentSyncHandler : TextDocumentSyncHandlerBase
{
    private readonly IWindowLanguageServer _logger;
    private readonly ILanguageServerFacade _server;
    private readonly DocumentStoreService _documentStoreService;
    private readonly CompilationService _compilationService;

    public TextDocumentSyncHandler(
        IWindowLanguageServer logger,
        ILanguageServerFacade server,
        DocumentStoreService documentStoreService,
        CompilationService compilationService
    )
    {
        _logger = logger;
        _server = server;
        _documentStoreService = documentStoreService;
        _compilationService = compilationService;
    }

    public override TextDocumentAttributes GetTextDocumentAttributes(DocumentUri uri)
    {
        return new TextDocumentAttributes(uri, "pdml");
    }

    protected override TextDocumentSyncRegistrationOptions CreateRegistrationOptions(
        TextSynchronizationCapability capability,
        ClientCapabilities clientCapabilities)
    {
        return new TextDocumentSyncRegistrationOptions
        {
            DocumentSelector = TextDocumentSelector.ForLanguage("pdml"),
            Change = TextDocumentSyncKind.Full
        };
    }

    public override Task<Unit> Handle(DidOpenTextDocumentParams request, CancellationToken cancellationToken)
    {
        _documentStoreService.Update(request.TextDocument.Uri, request.TextDocument.Text);
        _compilationService.NextCompilation();

        return Unit.Task;
    }

    public override Task<Unit> Handle(DidChangeTextDocumentParams request, CancellationToken cancellationToken)
    {
        TextDocumentContentChangeEvent[] changes = request.ContentChanges.ToArray();
        if (changes.Length != 1)
        {
            return Unit.Task;
        }

        _documentStoreService.Update(request.TextDocument.Uri, changes[0].Text);
        _compilationService.NextCompilation();

        return Unit.Task;
    }

    public override Task<Unit> Handle(DidSaveTextDocumentParams request, CancellationToken cancellationToken)
    {
        _documentStoreService.Update(request.TextDocument.Uri);
        _compilationService.NextCompilation();

        return Unit.Task;
    }

    public override Task<Unit> Handle(DidCloseTextDocumentParams request, CancellationToken cancellationToken)
    {
        _documentStoreService.Remove(request.TextDocument.Uri);
        _server.TextDocument.PublishDiagnostics(new PublishDiagnosticsParams
        {
            Diagnostics = new Container<Diagnostic>(),
            Uri = request.TextDocument.Uri
        });
        _compilationService.NextCompilation();
        return Unit.Task;
    }
}