using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace IpadCompile;

/// <summary>
/// Writes a call to <see cref="Breakpoints"/> in front of every statement of a project, on the statement's own line, so
/// line numbers in errors and stack traces stay right. Each call carries the locals that surely have a value there.
/// </summary>
public static class DebugWeaver
{
    public static CSharpCompilation Weave(CSharpCompilation compilation, IReadOnlySet<SyntaxTree> own, List<(string File, int Line)> places)
    {
        foreach (SyntaxTree tree in compilation.SyntaxTrees.Where(own.Contains).ToArray())
        {
            SemanticModel model = compilation.GetSemanticModel(tree);
            var calls = new List<(int At, string Text)>();
            foreach (StatementSyntax statement in tree.GetRoot().DescendantNodes().OfType<StatementSyntax>())
            {
                if (statement.Parent is not (BlockSyntax or SwitchSectionSyntax) || statement is BlockSyntax or LocalFunctionStatementSyntax ||
                    model.GetEnclosingSymbol(statement.SpanStart) is not IMethodSymbol method)
                {
                    continue;
                }

                string[] locals = [];
                if (model.AnalyzeDataFlow(statement) is { Succeeded: true } flow)
                {
                    locals = [.. flow.DefinitelyAssignedOnEntry
                        .Intersect(model.LookupSymbols(statement.SpanStart), SymbolEqualityComparer.Default)
                        .Where(symbol => Readable(symbol!) && symbol!.Locations[0].SourceSpan.Start < statement.SpanStart).Select(symbol => symbol!.Name).Distinct()];
                }

                bool self = !method.IsStatic && method.ContainingType.IsReferenceType && method.MethodKind is not MethodKind.LocalFunction and not MethodKind.AnonymousFunction;
                places.Add((tree.FilePath, tree.GetLineSpan(statement.Span).StartLinePosition.Line + 1));
                int place = places.Count - 1;
                calls.Add((statement.SpanStart,
                    $"if (global::IpadCompile.Breakpoints.At({place})) global::IpadCompile.Breakpoints.Hit({place}, {(self ? "this" : "null")}, " +
                    $"[{string.Join(", ", locals.Select(name => $"\"{name}\""))}], [{string.Join(", ", locals.Select(name => "@" + name))}]); "));
            }

            if (calls.Count == 0)
            {
                continue;
            }

            string text = tree.ToString();
            var woven = new StringBuilder(text.Length + calls.Count * 160);
            int from = 0;
            foreach ((int at, string call) in calls.OrderBy(call => call.At))
            {
                woven.Append(text, from, at - from).Append(call);
                from = at;
            }

            woven.Append(text, from, text.Length - from);
            compilation = compilation.ReplaceSyntaxTree(tree,
                CSharpSyntaxTree.ParseText(woven.ToString(), (CSharpParseOptions)tree.Options, tree.FilePath, Encoding.UTF8));
        }

        return compilation;
    }

    private static bool Readable(ISymbol symbol) => symbol switch
    {
        IParameterSymbol { IsThis: true } => false,
        IParameterSymbol parameter => parameter.RefKind is RefKind.None && Boxes(parameter.Type),
        ILocalSymbol local => !local.IsRef && Boxes(local.Type),
        _ => false,
    };

    private static bool Boxes(ITypeSymbol type) => !type.IsRefLikeType && type.TypeKind is not (TypeKind.Pointer or TypeKind.FunctionPointer);
}
