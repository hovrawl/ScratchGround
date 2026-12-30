using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;

namespace ScratchGround.Designer;

// Saving an element as a widget of the project's, and what one use of a widget says.
internal sealed partial class DesignerScene
{
    private const string WidgetArgumentPrefix = "widget-arg:";

    /// <summary>Writes the selected element into the project as a widget and uses that widget in its place.</summary>
    /// <returns>Whether it was written.</returns>
    internal bool MakeWidgetFromSelected()
    {
        if (projectWorkspace is null)
        {
            Notify("Open a project first, so the widget has a place to go.", isError: true);
            return false;
        }

        if (SceneDocumentMutations.FindNodeByPath(document, selectedNodePath) is not { Widget: null } node)
        {
            return false;
        }

        if (ProjectWriter.WhyNotAWidget(node) is { } why)
        {
            Notify($"This can't be a widget yet. {why}", isError: true);
            return false;
        }

        (ProjectWriteResult result, WidgetInvocationSpec? call) = ProjectWriter.CreateWidget(projectWorkspace, node);
        if (call is null)
        {
            Notify(result.Error ?? result.Message, isError: true);
            return false;
        }

        // The project needs the pieces it is painted with, as a saved scene would.
        SaveUsedPieces(new SceneDocument { RootNodes = [node] });
        MutateSelected(old => new SceneNode { Id = old.Id, Layout = old.Layout with { Padding = 0, Sides = null }, Widget = call });
        RefreshProject();
        Notify(result.Message);
        return true;
    }

    // Text without its quotes; anything else as the C# it is.
    private static string ArgumentText(string code) =>
        SyntaxFactory.ParseExpression(code) is LiteralExpressionSyntax { Token.Value: string text } ? text : code;

    private void SetWidgetArgument(string name, string value) => MutateSelected(node =>
    {
        if (node.Widget is not { Arguments: { } arguments } widget || !arguments.TryGetValue(name, out string? now))
        {
            return node;
        }

        bool text = SyntaxFactory.ParseExpression(now) is LiteralExpressionSyntax { Token.Value: string };
        string code = text ? CSharpSceneGenerator.Quote(value) : value.Trim();
        return code.Length == 0 || code == now
            ? node
            : node with { Widget = widget with { Arguments = new Dictionary<string, string>(arguments, StringComparer.Ordinal) { [name] = code } } };
    });
}
