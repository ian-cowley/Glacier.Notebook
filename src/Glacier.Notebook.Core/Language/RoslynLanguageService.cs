using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Models;
using Glacier.Sql.Parser;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Glacier.Notebook.Core.Language;

/// <summary>
/// Categorization for Roslyn completion entries surfaced inside notebook cells.
/// </summary>
public enum NotebookCompletionKind
{
    Variable,
    Method,
    Property,
    Field,
    Type,
    Namespace,
    Keyword,
    Snippet
}

/// <summary>
/// Single IntelliSense completion candidate returned by <see cref="RoslynLanguageService"/>.
/// </summary>
public sealed record NotebookCompletionItem(
    string Label,
    NotebookCompletionKind Kind,
    string Detail,
    string? Documentation = null,
    string? InsertText = null);

/// <summary>
/// Hover QuickInfo tooltip payload for a C# symbol at a cursor offset.
/// </summary>
public sealed record NotebookQuickInfo(
    string SymbolName,
    string Kind,
    string Signature,
    string? Documentation,
    int StartLine,
    int StartColumn,
    int EndLine,
    int EndColumn);

/// <summary>
/// Pure <c>Microsoft.CodeAnalysis.CSharp</c> language service providing Roslyn IntelliSense completions,
/// hover QuickInfo tooltips, and inline C#/SQL diagnostics over cumulative prior/dependency cells.
/// </summary>
public static class RoslynLanguageService
{
    private static readonly CSharpParseOptions s_scriptParseOptions =
        new(LanguageVersion.Latest, kind: SourceCodeKind.Script);

    private static readonly SymbolDisplayFormat s_quickInfoFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeParameters
            | SymbolDisplayMemberOptions.IncludeType
            | SymbolDisplayMemberOptions.IncludeContainingType,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType
            | SymbolDisplayParameterOptions.IncludeName
            | SymbolDisplayParameterOptions.IncludeDefaultValue,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    private static readonly string[] s_csharpKeywords =
    [
        "var", "int", "long", "double", "float", "decimal", "bool", "string",
        "using", "await", "async", "return", "if", "else", "for", "foreach",
        "while", "switch", "case", "new", "record", "class", "struct", "true", "false", "null"
    ];

    /// <summary>
    /// Computes completion candidates at <paramref name="caretOffset"/> using cumulative prior C# cells
    /// in <paramref name="document"/>.
    /// </summary>
    public static Task<IReadOnlyList<NotebookCompletionItem>> GetCompletionsAsync(
        NotebookDocument document,
        string cellId,
        string source,
        int caretOffset,
        IReadOnlyList<MetadataReference>? references = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(GetCompletions(document, cellId, source, caretOffset, references, cancellationToken));

    /// <summary>
    /// Synchronously computes completion candidates at <paramref name="caretOffset"/>.
    /// </summary>
    public static IReadOnlyList<NotebookCompletionItem> GetCompletions(
        NotebookDocument document,
        string cellId,
        string source,
        int caretOffset,
        IReadOnlyList<MetadataReference>? references = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        source ??= string.Empty;
        int clampedOffset = Math.Clamp(caretOffset, 0, source.Length);

        var cell = document.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is not null && cell.Kind != CellKind.CSharp)
        {
            return cell.Kind == CellKind.Sql
                ? GetSqlCompletions(document, source, clampedOffset)
                : Array.Empty<NotebookCompletionItem>();
        }

        var (compilation, tree, semanticModel) = BuildCompilationForCell(
            document, cellId, source, references, cancellationToken);

        // Extract identifier prefix immediately before caret.
        int prefixStart = clampedOffset;
        while (prefixStart > 0 && IsIdentifierChar(source[prefixStart - 1]))
            prefixStart--;
        string prefix = source[prefixStart..clampedOffset];

        // Check for dot member-access immediately before prefix.
        int dotPos = prefixStart - 1;
        while (dotPos >= 0 && char.IsWhiteSpace(source[dotPos]))
            dotPos--;

        var results = new List<NotebookCompletionItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (dotPos >= 0 && source[dotPos] == '.')
        {
            SyntaxTree dotTree = tree;
            SyntaxToken dotToken = dotTree.GetRoot(cancellationToken).FindToken(dotPos);
            ExpressionSyntax? receiver = FindMemberReceiver(dotToken);
            if (receiver is null && dotPos > 0)
            {
                SyntaxToken prevToken = dotTree.GetRoot(cancellationToken).FindToken(dotPos - 1);
                receiver = prevToken.Parent as ExpressionSyntax ?? prevToken.Parent?.AncestorsAndSelf().OfType<ExpressionSyntax>().FirstOrDefault();
            }
            if (receiver is not null)
            {
                ITypeSymbol? typeSymbol = semanticModel.GetTypeInfo(receiver, cancellationToken).Type;
                ISymbol? exprSymbol = semanticModel.GetSymbolInfo(receiver, cancellationToken).Symbol;
                INamespaceOrTypeSymbol? container = typeSymbol as INamespaceOrTypeSymbol ?? exprSymbol as INamespaceOrTypeSymbol;

                if (container is not null)
                {
                    bool staticOnly = exprSymbol is ITypeSymbol or INamespaceSymbol;
                    foreach (ISymbol sym in semanticModel.LookupSymbols(dotPos, container: container))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (sym.IsImplicitlyDeclared || sym.DeclaredAccessibility != Accessibility.Public)
                            continue;
                        if (sym.Kind is SymbolKind.Method or SymbolKind.Property or SymbolKind.Field or SymbolKind.NamedType or SymbolKind.Namespace)
                        {
                            if (sym is IMethodSymbol ms && ms.MethodKind != MethodKind.Ordinary)
                                continue;
                            if (staticOnly && sym is not INamespaceOrTypeSymbol && !sym.IsStatic)
                                continue;
                            if (!MatchesPrefix(sym.Name, prefix))
                                continue;
                            if (seen.Add(sym.Name))
                                results.Add(CreateCompletionItem(sym));
                        }
                    }

                    // Also include extension methods when receiver is a value expression.
                    if (!staticOnly && typeSymbol is not null)
                    {
                        foreach (ISymbol sym in semanticModel.LookupSymbols(dotPos, container: typeSymbol, includeReducedExtensionMethods: true))
                        {
                            if (sym is IMethodSymbol ext && ext.IsExtensionMethod && MatchesPrefix(ext.Name, prefix) && seen.Add(ext.Name))
                                results.Add(CreateCompletionItem(ext));
                        }
                    }
                }
            }

            return results
                .OrderBy(static r => GetMemberSortOrder(r.Kind))
                .ThenBy(static r => r.Label, StringComparer.OrdinalIgnoreCase)
                .Take(128)
                .ToList();
        }

        // Lexical / scope completions.
        int lookupPos = Math.Min(clampedOffset, source.Length);
        foreach (ISymbol sym in semanticModel.LookupSymbols(lookupPos))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sym.IsImplicitlyDeclared)
                continue;
            if (sym is IMethodSymbol ms && ms.MethodKind != MethodKind.Ordinary)
                continue;
            if (!MatchesPrefix(sym.Name, prefix))
                continue;
            if (seen.Add(sym.Name))
                results.Add(CreateCompletionItem(sym));
        }

        foreach (string kw in s_csharpKeywords)
        {
            if (MatchesPrefix(kw, prefix) && seen.Add(kw))
            {
                results.Add(new NotebookCompletionItem(kw, NotebookCompletionKind.Keyword, "C# keyword", null, kw));
            }
        }

        return results
            .OrderBy(r => string.IsNullOrEmpty(prefix) ? 1 : (r.Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            .ThenBy(static r => r.Kind)
            .ThenBy(static r => r.Label, StringComparer.OrdinalIgnoreCase)
            .Take(64)
            .ToList();
    }

    /// <summary>
    /// Returns hover QuickInfo metadata for the symbol at <paramref name="caretOffset"/>.
    /// </summary>
    public static Task<NotebookQuickInfo?> GetQuickInfoAsync(
        NotebookDocument document,
        string cellId,
        string source,
        int caretOffset,
        IReadOnlyList<MetadataReference>? references = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(GetQuickInfo(document, cellId, source, caretOffset, references, cancellationToken));

    /// <summary>
    /// Synchronously resolves hover QuickInfo metadata for the symbol at <paramref name="caretOffset"/>.
    /// </summary>
    public static NotebookQuickInfo? GetQuickInfo(
        NotebookDocument document,
        string cellId,
        string source,
        int caretOffset,
        IReadOnlyList<MetadataReference>? references = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrEmpty(source))
            return null;

        int clampedOffset = Math.Clamp(caretOffset, 0, source.Length);
        if (clampedOffset == source.Length && clampedOffset > 0)
            clampedOffset--;

        var cell = document.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is not null && cell.Kind != CellKind.CSharp)
            return null;

        var (_, tree, semanticModel) = BuildCompilationForCell(document, cellId, source, references, cancellationToken);
        SyntaxNode root = tree.GetRoot(cancellationToken);

        SyntaxToken token = root.FindToken(clampedOffset);
        if (!token.Span.Contains(clampedOffset) && clampedOffset > 0)
        {
            SyntaxToken prev = root.FindToken(clampedOffset - 1);
            if (prev.IsKind(SyntaxKind.IdentifierToken))
                token = prev;
        }

        if (token.IsKind(SyntaxKind.None) || token.Span.IsEmpty)
            return null;

        SyntaxNode? node = token.Parent;
        if (node is null)
            return null;

        ISymbol? symbol = semanticModel.GetDeclaredSymbol(node, cancellationToken);
        if (symbol is null)
        {
            var info = semanticModel.GetSymbolInfo(node, cancellationToken);
            symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        }

        if (symbol is null && node is ExpressionSyntax expr)
        {
            ITypeSymbol? type = semanticModel.GetTypeInfo(expr, cancellationToken).Type;
            if (type is not null)
                symbol = type;
        }

        if (symbol is null)
            return null;

        FileLinePositionSpan span = tree.GetLineSpan(token.Span, cancellationToken);
        string signature = symbol.ToDisplayString(s_quickInfoFormat);
        string? docs = ExtractSummaryXmlDoc(symbol);

        return new NotebookQuickInfo(
            SymbolName: symbol.Name,
            Kind: symbol.Kind.ToString(),
            Signature: signature,
            Documentation: docs,
            StartLine: span.StartLinePosition.Line + 1,
            StartColumn: span.StartLinePosition.Character + 1,
            EndLine: span.EndLinePosition.Line + 1,
            EndColumn: span.EndLinePosition.Character + 1);
    }

    /// <summary>
    /// Computes inline compiler or SQL syntax diagnostics for <paramref name="cellId"/>.
    /// </summary>
    public static Task<IReadOnlyList<CellDiagnostic>> GetDiagnosticsAsync(
        NotebookDocument document,
        string cellId,
        string source,
        IReadOnlyList<MetadataReference>? references = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(GetDiagnostics(document, cellId, source, references, cancellationToken));

    /// <summary>
    /// Synchronously computes inline compiler or SQL syntax diagnostics for <paramref name="cellId"/>.
    /// </summary>
    public static IReadOnlyList<CellDiagnostic> GetDiagnostics(
        NotebookDocument document,
        string cellId,
        string source,
        IReadOnlyList<MetadataReference>? references = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        source ??= string.Empty;

        var cell = document.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        CellKind kind = cell?.Kind ?? CellKind.CSharp;

        if (kind == CellKind.Markdown)
            return Array.Empty<CellDiagnostic>();

        if (kind == CellKind.Sql)
            return GetSqlDiagnostics(source);

        var (compilation, tree, _) = BuildCompilationForCell(document, cellId, source, references, cancellationToken);
        var diagnostics = new List<CellDiagnostic>();
        foreach (Diagnostic diag in compilation.GetDiagnostics(cancellationToken))
        {
            if (diag.Severity == DiagnosticSeverity.Hidden)
                continue;
            if (diag.Location.SourceTree != tree)
                continue;

            FileLinePositionSpan span = diag.Location.GetLineSpan();
            diagnostics.Add(new CellDiagnostic(
                Severity: diag.Severity.ToString(),
                Id: diag.Id,
                Message: diag.GetMessage(),
                StartLine: span.StartLinePosition.Line + 1,
                StartColumn: span.StartLinePosition.Character + 1,
                EndLine: span.EndLinePosition.Line + 1,
                EndColumn: span.EndLinePosition.Character + 1));
        }
        return diagnostics;
    }

    private static (CSharpCompilation Compilation, SyntaxTree TargetTree, SemanticModel Model) BuildCompilationForCell(
        NotebookDocument document,
        string targetCellId,
        string targetSource,
        IReadOnlyList<MetadataReference>? references,
        CancellationToken ct)
    {
        IReadOnlyList<MetadataReference> refs = references ?? RoslynNotebookKernel.DefaultMetadataReferences;
        CSharpCompilationOptions options = RoslynNotebookKernel.ScriptCompilationOptions;

        CSharpCompilation? previous = null;
        int index = 0;

        // Determine context cells: upstream dependency cells + preceding cells in document order.
        var graph = Reactivity.CellDependencyAnalyzer.Analyze(document);
        var targetNode = graph.Nodes.FirstOrDefault(n => string.Equals(n.CellId, targetCellId, StringComparison.Ordinal));
        var upstreamIds = targetNode is not null
            ? new HashSet<string>(targetNode.UpstreamCellIds, StringComparer.Ordinal)
            : [];

        bool foundTarget = false;
        foreach (NotebookCell cell in document.Cells)
        {
            ct.ThrowIfCancellationRequested();
            if (string.Equals(cell.Id, targetCellId, StringComparison.Ordinal))
            {
                foundTarget = true;
                continue;
            }

            if (cell.Kind != CellKind.CSharp || string.IsNullOrWhiteSpace(cell.Source))
                continue;

            if (!foundTarget || upstreamIds.Contains(cell.Id))
            {
                SyntaxTree priorTree = CSharpSyntaxTree.ParseText(cell.Source, s_scriptParseOptions, cancellationToken: ct);
                var nextComp = CSharpCompilation.CreateScriptCompilation(
                    assemblyName: $"GlacierNotebook_LS_{index++}",
                    syntaxTree: priorTree,
                    references: refs,
                    options: options,
                    previousScriptCompilation: previous,
                    returnType: typeof(object),
                    globalsType: typeof(NotebookHostGlobals));

                // Only chain error-free prior submissions so broken earlier cells do not break chaining.
                if (!nextComp.GetDiagnostics(ct).Any(static d => d.Severity == DiagnosticSeverity.Error))
                {
                    previous = nextComp;
                }
            }
        }

        SyntaxTree targetTree = CSharpSyntaxTree.ParseText(targetSource, s_scriptParseOptions, cancellationToken: ct);
        var targetCompilation = CSharpCompilation.CreateScriptCompilation(
            assemblyName: $"GlacierNotebook_LS_Target_{index}",
            syntaxTree: targetTree,
            references: refs,
            options: options,
            previousScriptCompilation: previous,
            returnType: typeof(object),
            globalsType: typeof(NotebookHostGlobals));

        SemanticModel model = targetCompilation.GetSemanticModel(targetTree);
        return (targetCompilation, targetTree, model);
    }

    private static ExpressionSyntax? FindMemberReceiver(SyntaxToken dotToken)
    {
        if (dotToken.Parent is MemberAccessExpressionSyntax ma)
            return ma.Expression;

        if (dotToken.Parent is QualifiedNameSyntax qn)
            return qn.Left;

        SyntaxNode? current = dotToken.Parent;
        while (current is not null)
        {
            if (current is MemberAccessExpressionSyntax memberAccess)
                return memberAccess.Expression;
            if (current is QualifiedNameSyntax qualifiedName)
                return qualifiedName.Left;
            current = current.Parent;
        }
        return null;
    }

    private static IReadOnlyList<CellDiagnostic> GetSqlDiagnostics(string sqlText)
    {
        var diagnostics = new List<CellDiagnostic>();
        List<string> statements = SqlCellExecutor.SplitStatements(sqlText);
        foreach (string stmt in statements)
        {
            try
            {
                var lexer = new SqlLexer(stmt, allowParameters: true);
                var tokens = lexer.Tokenize();
                var parser = new TSqlParser(tokens);
                _ = parser.Parse();
            }
            catch (SqlSyntaxException ex)
            {
                int line = Math.Max(1, ex.Line);
                int col = Math.Max(1, ex.Column);
                diagnostics.Add(new CellDiagnostic("Error", "SQL0001", ex.Message, line, col, line, col + 1));
            }
            catch (Exception ex)
            {
                diagnostics.Add(new CellDiagnostic("Error", "SQL0001", ex.Message, 1, 1, 1, 2));
            }
        }
        return diagnostics;
    }

    private static IReadOnlyList<NotebookCompletionItem> GetSqlCompletions(
        NotebookDocument document,
        string source,
        int caretOffset)
    {
        int prefixStart = caretOffset;
        while (prefixStart > 0 && IsIdentifierChar(source[prefixStart - 1]))
            prefixStart--;
        string prefix = source[prefixStart..caretOffset];

        var items = new List<NotebookCompletionItem>();
        var graph = Reactivity.CellDependencyAnalyzer.Analyze(document);
        foreach (var node in graph.Nodes)
        {
            foreach (string def in node.Defines)
            {
                if (MatchesPrefix(def, prefix))
                {
                    items.Add(new NotebookCompletionItem(def, NotebookCompletionKind.Variable, "Notebook symbol / DataFrame or @parameter", null, def));
                }
            }
        }

        string[] sqlKeywords = ["SELECT", "FROM", "WHERE", "WITH", "OVER", "PARTITION BY", "ORDER BY", "GROUP BY", "INNER JOIN", "LEFT JOIN", "UNION ALL", "CASE WHEN"];
        foreach (string kw in sqlKeywords)
        {
            if (MatchesPrefix(kw, prefix))
            {
                items.Add(new NotebookCompletionItem(kw, NotebookCompletionKind.Keyword, "SQL clause", null, kw));
            }
        }

        return items.DistinctBy(static i => i.Label, StringComparer.OrdinalIgnoreCase).Take(48).ToList();
    }

    private static NotebookCompletionItem CreateCompletionItem(ISymbol sym)
    {
        NotebookCompletionKind kind = sym.Kind switch
        {
            SymbolKind.Local or SymbolKind.Parameter or SymbolKind.RangeVariable => NotebookCompletionKind.Variable,
            SymbolKind.Method => NotebookCompletionKind.Method,
            SymbolKind.Property => NotebookCompletionKind.Property,
            SymbolKind.Field => NotebookCompletionKind.Field,
            SymbolKind.NamedType => NotebookCompletionKind.Type,
            SymbolKind.Namespace => NotebookCompletionKind.Namespace,
            _ => NotebookCompletionKind.Variable
        };

        string detail = sym.ToDisplayString(s_quickInfoFormat);
        string? docs = ExtractSummaryXmlDoc(sym);
        return new NotebookCompletionItem(sym.Name, kind, detail, docs, sym.Name);
    }

    private static string? ExtractSummaryXmlDoc(ISymbol symbol)
    {
        string? xml = symbol.GetDocumentationCommentXml();
        if (string.IsNullOrWhiteSpace(xml))
            return null;

        try
        {
            var doc = XDocument.Parse(xml);
            string? summary = doc.Root?.Element("summary")?.Value;
            if (string.IsNullOrWhiteSpace(summary))
                return null;
            return string.Join(' ', summary.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }
        catch
        {
            return null;
        }
    }

    private static int GetMemberSortOrder(NotebookCompletionKind kind) => kind switch
    {
        NotebookCompletionKind.Variable => 0,
        NotebookCompletionKind.Property => 1,
        NotebookCompletionKind.Field => 2,
        NotebookCompletionKind.Method => 3,
        NotebookCompletionKind.Type => 4,
        NotebookCompletionKind.Namespace => 5,
        NotebookCompletionKind.Keyword => 6,
        _ => 7
    };

    private static bool MatchesPrefix(string candidate, string prefix)
        => string.IsNullOrEmpty(prefix) || candidate.Contains(prefix, StringComparison.OrdinalIgnoreCase);

    private static bool IsIdentifierChar(char ch)
        => char.IsLetterOrDigit(ch) || ch == '_' || ch == '@';
}
