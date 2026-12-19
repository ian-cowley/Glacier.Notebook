using System;
using System.Collections.Generic;
using System.Linq;
using Glacier.Notebook.Core.Models;
using Glacier.Sql.Parser;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Glacier.Notebook.Core.Reactivity;

/// <summary>
/// Static and syntax-aware dependency analyzer for C# and SQL notebook cells.
/// Builds a directed acyclic graph (DAG) with deterministic topological ordering,
/// transitive downstream cascade sets, and explicit cycle detection.
/// </summary>
public static class CellDependencyAnalyzer
{
    private static readonly CSharpParseOptions s_scriptParseOptions =
        new(LanguageVersion.Latest, kind: SourceCodeKind.Script);

    /// <summary>
    /// Analyzes all cells in <paramref name="document"/> and returns the cell dependency graph.
    /// </summary>
    public static NotebookDependencyGraph Analyze(NotebookDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        int count = document.Cells.Count;
        var cellIndexById = new Dictionary<string, int>(count, StringComparer.Ordinal);
        var declarations = new List<HashSet<string>>(count);
        var mutations = new List<HashSet<string>>(count);
        var references = new List<HashSet<string>>(count);

        for (int i = 0; i < count; i++)
        {
            var cell = document.Cells[i];
            cellIndexById[cell.Id] = i;

            var declSet = new HashSet<string>(StringComparer.Ordinal);
            var mutSet = new HashSet<string>(StringComparer.Ordinal);
            var refSet = new HashSet<string>(StringComparer.Ordinal);

            if (cell.Kind == CellKind.CSharp)
            {
                AnalyzeCSharpCell(cell.Source, declSet, mutSet, refSet);
            }
            else if (cell.Kind == CellKind.Sql)
            {
                AnalyzeSqlCell(cell.Source, refSet);
            }

            declarations.Add(declSet);
            mutations.Add(mutSet);
            references.Add(refSet);
        }

        // Map each symbol to defining and mutating cell indices in document order.
        var producersBySymbol = new Dictionary<string, List<(int Index, bool IsDeclaration)>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            foreach (string sym in declarations[i])
            {
                if (!producersBySymbol.TryGetValue(sym, out var list))
                {
                    list = [];
                    producersBySymbol[sym] = list;
                }
                list.Add((i, true));
            }
            foreach (string sym in mutations[i])
            {
                if (!producersBySymbol.TryGetValue(sym, out var list))
                {
                    list = [];
                    producersBySymbol[sym] = list;
                }
                list.Add((i, false));
            }
        }

        var upstreamSets = new HashSet<int>[count];
        var downstreamSets = new HashSet<int>[count];
        for (int i = 0; i < count; i++)
        {
            upstreamSets[i] = [];
            downstreamSets[i] = [];
        }

        for (int consumer = 0; consumer < count; consumer++)
        {
            // Link references to the nearest preceding producer, or first declaration if defined later (reactive out-of-order).
            foreach (string sym in references[consumer])
            {
                if (!producersBySymbol.TryGetValue(sym, out var producers) || producers.Count == 0)
                    continue;

                int? chosen = null;
                for (int p = producers.Count - 1; p >= 0; p--)
                {
                    int prodIdx = producers[p].Index;
                    if (prodIdx < consumer)
                    {
                        chosen = prodIdx;
                        break;
                    }
                }

                if (!chosen.HasValue)
                {
                    foreach (var prod in producers)
                    {
                        if (prod.Index != consumer && prod.IsDeclaration)
                        {
                            chosen = prod.Index;
                            break;
                        }
                    }
                }

                if (chosen.HasValue && chosen.Value != consumer)
                {
                    int prodIdx = chosen.Value;
                    upstreamSets[consumer].Add(prodIdx);
                    downstreamSets[prodIdx].Add(consumer);
                }
            }

            // If a cell mutates a symbol declared earlier without reading it directly, preserve ordering edge.
            foreach (string sym in mutations[consumer])
            {
                if (!producersBySymbol.TryGetValue(sym, out var producers))
                    continue;
                for (int p = producers.Count - 1; p >= 0; p--)
                {
                    int prodIdx = producers[p].Index;
                    if (prodIdx < consumer && producers[p].IsDeclaration)
                    {
                        upstreamSets[consumer].Add(prodIdx);
                        downstreamSets[prodIdx].Add(consumer);
                        break;
                    }
                }
            }
        }

        // Kahn topological sort using document order as priority tie-breaker.
        var inDegree = new int[count];
        for (int i = 0; i < count; i++)
            inDegree[i] = upstreamSets[i].Count;

        var ready = new SortedSet<int>();
        for (int i = 0; i < count; i++)
        {
            if (inDegree[i] == 0)
                ready.Add(i);
        }

        var topoOrder = new List<string>(count);
        var visited = new bool[count];
        while (ready.Count > 0)
        {
            int cur = ready.Min;
            ready.Remove(cur);
            visited[cur] = true;
            topoOrder.Add(document.Cells[cur].Id);

            foreach (int next in downstreamSets[cur])
            {
                inDegree[next]--;
                if (inDegree[next] == 0)
                    ready.Add(next);
            }
        }

        var cycleGroups = new List<IReadOnlyList<string>>();
        var inCycle = new bool[count];
        if (topoOrder.Count < count)
        {
            // Compute true SCCs so acyclic nodes downstream of a cycle are not falsely flagged InCycle.
            int nextIndex = 0;
            var disc = new int[count];
            var low = new int[count];
            var onStack = new bool[count];
            var stack = new Stack<int>();
            Array.Fill(disc, -1);

            void StrongConnect(int v)
            {
                disc[v] = low[v] = nextIndex++;
                stack.Push(v);
                onStack[v] = true;

                foreach (int w in downstreamSets[v])
                {
                    if (disc[w] == -1)
                    {
                        StrongConnect(w);
                        low[v] = Math.Min(low[v], low[w]);
                    }
                    else if (onStack[w])
                    {
                        low[v] = Math.Min(low[v], disc[w]);
                    }
                }

                if (low[v] == disc[v])
                {
                    var scc = new List<int>();
                    while (true)
                    {
                        int w = stack.Pop();
                        onStack[w] = false;
                        scc.Add(w);
                        if (w == v) break;
                    }

                    bool isSelfLoop = scc.Count == 1 && downstreamSets[scc[0]].Contains(scc[0]);
                    if (scc.Count > 1 || isSelfLoop)
                    {
                        var group = new List<string>(scc.Count);
                        foreach (int idx in scc.OrderBy(static x => x))
                        {
                            inCycle[idx] = true;
                            group.Add(document.Cells[idx].Id);
                        }
                        cycleGroups.Add(group);
                    }
                }
            }

            for (int i = 0; i < count; i++)
            {
                if (!visited[i] && disc[i] == -1)
                    StrongConnect(i);
            }
        }

        var nodes = new List<CellDependencyNode>(count);
        for (int i = 0; i < count; i++)
        {
            var defines = new HashSet<string>(declarations[i], StringComparer.Ordinal);
            defines.UnionWith(mutations[i]);

            nodes.Add(new CellDependencyNode(
                CellId: document.Cells[i].Id,
                Defines: defines.OrderBy(static s => s, StringComparer.Ordinal).ToList(),
                References: references[i].OrderBy(static s => s, StringComparer.Ordinal).ToList(),
                UpstreamCellIds: upstreamSets[i].OrderBy(static idx => idx).Select(idx => document.Cells[idx].Id).ToList(),
                DownstreamCellIds: downstreamSets[i].OrderBy(static idx => idx).Select(idx => document.Cells[idx].Id).ToList(),
                InCycle: inCycle[i]));
        }

        return new NotebookDependencyGraph(nodes, topoOrder, cycleGroups);
    }

    /// <summary>
    /// Computes the ordered list of transitive downstream cell IDs (respecting topological order)
    /// that depend on <paramref name="originCellId"/>.
    /// </summary>
    public static IReadOnlyList<string> GetCascadeExecutionOrder(
        NotebookDependencyGraph graph,
        string originCellId,
        bool includeOrigin = false)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (string.IsNullOrWhiteSpace(originCellId))
            return Array.Empty<string>();

        var nodeById = BuildUniqueNodeMap(graph.Nodes);
        if (!nodeById.ContainsKey(originCellId))
            return Array.Empty<string>();

        var affected = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();

        if (includeOrigin)
            affected.Add(originCellId);

        foreach (string child in nodeById[originCellId].DownstreamCellIds)
        {
            if (affected.Add(child))
                queue.Enqueue(child);
        }

        while (queue.Count > 0)
        {
            string cur = queue.Dequeue();
            if (!nodeById.TryGetValue(cur, out var node))
                continue;
            foreach (string next in node.DownstreamCellIds)
            {
                if (affected.Add(next))
                    queue.Enqueue(next);
            }
        }

        if (affected.Count == 0)
            return Array.Empty<string>();

        var ordered = new List<string>(affected.Count);
        foreach (string id in graph.TopologicalOrder)
        {
            if (affected.Contains(id))
                ordered.Add(id);
        }
        return ordered;
    }

    /// <summary>
    /// Returns the topologically ordered cells that consume or depend on <paramref name="variableName"/>
    /// (including transitive dependents).
    /// </summary>
    public static IReadOnlyList<string> GetVariableCascadeOrder(
        NotebookDependencyGraph graph,
        string variableName)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (string.IsNullOrWhiteSpace(variableName))
            return Array.Empty<string>();

        var nodeById = BuildUniqueNodeMap(graph.Nodes);
        var affected = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();

        foreach (var node in graph.Nodes)
        {
            if (node.References.Any(r => string.Equals(r, variableName, StringComparison.OrdinalIgnoreCase)))
            {
                if (affected.Add(node.CellId))
                    queue.Enqueue(node.CellId);
            }
        }

        while (queue.Count > 0)
        {
            string cur = queue.Dequeue();
            if (!nodeById.TryGetValue(cur, out var node))
                continue;
            foreach (string next in node.DownstreamCellIds)
            {
                if (affected.Add(next))
                    queue.Enqueue(next);
            }
        }

        if (affected.Count == 0)
            return Array.Empty<string>();

        var ordered = new List<string>(affected.Count);
        foreach (string id in graph.TopologicalOrder)
        {
            if (affected.Contains(id))
                ordered.Add(id);
        }
        return ordered;
    }

    private static void AnalyzeCSharpCell(
        string source,
        HashSet<string> declarations,
        HashSet<string> mutations,
        HashSet<string> references)
    {
        if (string.IsNullOrWhiteSpace(source))
            return;

        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, s_scriptParseOptions);
        var root = tree.GetCompilationUnitRoot();

        // Collect top-level declarations first so self-references inside the same cell do not create external edges.
        var topLevelDeclared = new HashSet<string>(StringComparer.Ordinal);
        foreach (MemberDeclarationSyntax member in root.Members)
        {
            switch (member)
            {
                case FieldDeclarationSyntax fieldDecl:
                    foreach (VariableDeclaratorSyntax v in fieldDecl.Declaration.Variables)
                    {
                        topLevelDeclared.Add(v.Identifier.ValueText);
                        declarations.Add(v.Identifier.ValueText);
                    }
                    break;
                case GlobalStatementSyntax globalStmt:
                    CollectTopLevelStatementDeclarations(globalStmt.Statement, topLevelDeclared, declarations);
                    break;
                case BaseTypeDeclarationSyntax typeDecl:
                    topLevelDeclared.Add(typeDecl.Identifier.ValueText);
                    declarations.Add(typeDecl.Identifier.ValueText);
                    break;
                case DelegateDeclarationSyntax delDecl:
                    topLevelDeclared.Add(delDecl.Identifier.ValueText);
                    declarations.Add(delDecl.Identifier.ValueText);
                    break;
            }
        }

        var walker = new CSharpSymbolWalker(topLevelDeclared, declarations, mutations, references);
        walker.Visit(root);

        // Remove symbols declared in this cell from external references unless reassigned before declaration.
        references.ExceptWith(declarations);
    }

    private static void CollectTopLevelStatementDeclarations(
        StatementSyntax statement,
        HashSet<string> topLevelDeclared,
        HashSet<string> declarations)
    {
        switch (statement)
        {
            case LocalDeclarationStatementSyntax localDecl:
                foreach (VariableDeclaratorSyntax v in localDecl.Declaration.Variables)
                {
                    topLevelDeclared.Add(v.Identifier.ValueText);
                    declarations.Add(v.Identifier.ValueText);
                }
                break;

            case LocalFunctionStatementSyntax localFn:
                topLevelDeclared.Add(localFn.Identifier.ValueText);
                declarations.Add(localFn.Identifier.ValueText);
                break;

            case BlockSyntax block:
                foreach (StatementSyntax inner in block.Statements)
                    CollectTopLevelStatementDeclarations(inner, topLevelDeclared, declarations);
                break;
        }
    }

    private sealed class CSharpSymbolWalker(
        HashSet<string> topLevelDeclared,
        HashSet<string> declarations,
        HashSet<string> mutations,
        HashSet<string> references) : CSharpSyntaxWalker
    {
        private readonly Stack<HashSet<string>> _localScopes = new();
        private int _nestedCallableDepth;

        private bool IsLocal(string name)
        {
            foreach (var scope in _localScopes)
            {
                if (scope.Contains(name))
                    return true;
            }
            return false;
        }

        private void DeclareLocal(string name)
        {
            if (_localScopes.Count > 0)
                _localScopes.Peek().Add(name);
        }

        public override void VisitBlock(BlockSyntax node)
        {
            _localScopes.Push(new HashSet<string>(StringComparer.Ordinal));
            try
            {
                base.VisitBlock(node);
            }
            finally
            {
                _localScopes.Pop();
            }
        }

        public override void VisitLocalFunctionStatement(LocalFunctionStatementSyntax node)
        {
            _nestedCallableDepth++;
            _localScopes.Push(new HashSet<string>(StringComparer.Ordinal));
            try
            {
                foreach (ParameterSyntax p in node.ParameterList.Parameters)
                    DeclareLocal(p.Identifier.ValueText);
                base.VisitLocalFunctionStatement(node);
            }
            finally
            {
                _localScopes.Pop();
                _nestedCallableDepth--;
            }
        }

        public override void VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node)
        {
            _nestedCallableDepth++;
            _localScopes.Push(new HashSet<string>(StringComparer.Ordinal));
            try
            {
                DeclareLocal(node.Parameter.Identifier.ValueText);
                base.VisitSimpleLambdaExpression(node);
            }
            finally
            {
                _localScopes.Pop();
                _nestedCallableDepth--;
            }
        }

        public override void VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node)
        {
            _nestedCallableDepth++;
            _localScopes.Push(new HashSet<string>(StringComparer.Ordinal));
            try
            {
                foreach (ParameterSyntax p in node.ParameterList.Parameters)
                    DeclareLocal(p.Identifier.ValueText);
                base.VisitParenthesizedLambdaExpression(node);
            }
            finally
            {
                _localScopes.Pop();
                _nestedCallableDepth--;
            }
        }

        public override void VisitMethodDeclaration(MethodDeclarationSyntax node)
        {
            _nestedCallableDepth++;
            _localScopes.Push(new HashSet<string>(StringComparer.Ordinal));
            try
            {
                foreach (ParameterSyntax p in node.ParameterList.Parameters)
                    DeclareLocal(p.Identifier.ValueText);
                base.VisitMethodDeclaration(node);
            }
            finally
            {
                _localScopes.Pop();
                _nestedCallableDepth--;
            }
        }

        public override void VisitForEachStatement(ForEachStatementSyntax node)
        {
            _localScopes.Push(new HashSet<string>(StringComparer.Ordinal));
            try
            {
                DeclareLocal(node.Identifier.ValueText);
                base.VisitForEachStatement(node);
            }
            finally
            {
                _localScopes.Pop();
            }
        }

        public override void VisitForStatement(ForStatementSyntax node)
        {
            _localScopes.Push(new HashSet<string>(StringComparer.Ordinal));
            try
            {
                if (node.Declaration != null)
                {
                    foreach (VariableDeclaratorSyntax v in node.Declaration.Variables)
                        DeclareLocal(v.Identifier.ValueText);
                }
                base.VisitForStatement(node);
            }
            finally
            {
                _localScopes.Pop();
            }
        }

        public override void VisitLocalDeclarationStatement(LocalDeclarationStatementSyntax node)
        {
            if (_localScopes.Count > 0)
            {
                foreach (VariableDeclaratorSyntax v in node.Declaration.Variables)
                    DeclareLocal(v.Identifier.ValueText);
            }
            base.VisitLocalDeclarationStatement(node);
        }

        public override void VisitAssignmentExpression(AssignmentExpressionSyntax node)
        {
            if (_nestedCallableDepth == 0 && node.Left is IdentifierNameSyntax id)
            {
                string name = id.Identifier.ValueText;
                if (!topLevelDeclared.Contains(name) && !IsLocal(name))
                {
                    mutations.Add(name);
                    if (node.Kind() != SyntaxKind.SimpleAssignmentExpression)
                    {
                        references.Add(name);
                    }
                    Visit(node.Right);
                    return;
                }
            }
            base.VisitAssignmentExpression(node);
        }

        public override void VisitInvocationExpression(InvocationExpressionSyntax node)
        {
            string? methodName = node.Expression switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "State" }, Name: IdentifierNameSyntax member } => $"State.{member.Identifier.ValueText}",
                MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "State" }, Name: GenericNameSyntax genericMember } => $"State.{genericMember.Identifier.ValueText}",
                GenericNameSyntax g => g.Identifier.ValueText,
                _ => null
            };

            if (methodName is not null && node.ArgumentList.Arguments.Count > 0 &&
                node.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax lit &&
                lit.IsKind(SyntaxKind.StringLiteralExpression))
            {
                string key = lit.Token.ValueText;
                if (!string.IsNullOrWhiteSpace(key))
                {
                    if (methodName is "Set" or "State.Set" or "Slider" or "Dropdown" or "Toggle" or "TextInput")
                    {
                        declarations.Add(key);
                    }
                    else if (methodName is "Get" or "State.Get")
                    {
                        references.Add(key);
                    }
                }
            }

            base.VisitInvocationExpression(node);
        }

        public override void VisitIdentifierName(IdentifierNameSyntax node)
        {
            // Ignore right-hand side of member access (e.g. foo.Bar -> Bar is not a free variable)
            if (node.Parent is MemberAccessExpressionSyntax ma && ma.Name == node)
                return;

            // Ignore named argument labels (e.g. title: "X")
            if (node.Parent is NameColonSyntax)
                return;

            string name = node.Identifier.ValueText;
            if (string.IsNullOrEmpty(name) || name == "var")
                return;

            if (!IsLocal(name) && !topLevelDeclared.Contains(name))
            {
                references.Add(name);
            }

            base.VisitIdentifierName(node);
        }
    }

    private static void AnalyzeSqlCell(string sqlText, HashSet<string> references)
    {
        if (string.IsNullOrWhiteSpace(sqlText))
            return;

        List<Token> tokens;
        try
        {
            var lexer = new SqlLexer(sqlText, allowParameters: true);
            tokens = lexer.Tokenize();
        }
        catch
        {
            return;
        }

        var cteAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Type == TokenType.Parameter)
            {
                string paramName = tok.Text.TrimStart('@', '$', '?');
                if (!string.IsNullOrWhiteSpace(paramName))
                    references.Add(paramName);
                continue;
            }

            if (tok.Type == TokenType.With)
            {
                // Scan CTE definitions: WITH [RECURSIVE] cte1 [(cols)] AS (...), cte2 AS (...)
                int j = i + 1;
                if (j < tokens.Count && tokens[j].Type == TokenType.Identifier &&
                    tokens[j].Text.Equals("RECURSIVE", StringComparison.OrdinalIgnoreCase))
                {
                    j++;
                }

                while (j < tokens.Count && tokens[j].Type == TokenType.Identifier)
                {
                    cteAliases.Add(tokens[j].Text);
                    j++;
                    if (j < tokens.Count && tokens[j].Type == TokenType.OpenParenthesis)
                    {
                        int depth = 1;
                        j++;
                        while (j < tokens.Count && depth > 0)
                        {
                            if (tokens[j].Type == TokenType.OpenParenthesis) depth++;
                            else if (tokens[j].Type == TokenType.CloseParenthesis) depth--;
                            j++;
                        }
                    }

                    if (j < tokens.Count && tokens[j].Type == TokenType.As)
                    {
                        j++;
                        if (j < tokens.Count && tokens[j].Type == TokenType.OpenParenthesis)
                        {
                            int depth = 1;
                            j++;
                            while (j < tokens.Count && depth > 0)
                            {
                                if (tokens[j].Type == TokenType.OpenParenthesis) depth++;
                                else if (tokens[j].Type == TokenType.CloseParenthesis) depth--;
                                j++;
                            }
                        }
                    }

                    if (j < tokens.Count && tokens[j].Type == TokenType.Comma)
                    {
                        j++;
                        continue;
                    }
                    break;
                }
                continue;
            }

            if (tok.Type is TokenType.From or TokenType.Join)
            {
                if (i + 1 < tokens.Count && tokens[i + 1].Type == TokenType.Identifier)
                {
                    // Skip table-valued functions like READ_PARQUET(...)
                    if (i + 2 < tokens.Count && tokens[i + 2].Type == TokenType.OpenParenthesis)
                        continue;

                    string tableName = tokens[i + 1].Text;
                    if (!cteAliases.Contains(tableName))
                    {
                        references.Add(tableName);
                    }
                }
            }
        }
    }

    private static Dictionary<string, CellDependencyNode> BuildUniqueNodeMap(IReadOnlyList<CellDependencyNode> nodes)
    {
        var map = new Dictionary<string, CellDependencyNode>(nodes.Count, StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            map.TryAdd(node.CellId, node);
        }
        return map;
    }
}
