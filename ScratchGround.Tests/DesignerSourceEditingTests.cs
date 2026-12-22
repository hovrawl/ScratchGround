using System.Text;
using ScratchGround.Designer;
using ScratchGround.Designer.Source;

namespace ScratchGround.Tests;

public sealed class DesignerSourceFilesTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "sg-source-" + Guid.NewGuid().ToString("N"));

    public DesignerSourceFilesTests() => Directory.CreateDirectory(root);

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ListingSkipsBuildOutputAndSortsThePaths()
    {
        Write("Widgets/Card.cs", "class Card {}");
        Write("App.cs", "class App {}");
        Write("obj/Debug/Gen.cs", "class Gen {}");
        Write("bin/Out.cs", "class Out {}");
        Write("notes.txt", "not code");

        Assert.Equal(["App.cs", "Widgets/Card.cs"], SourceFiles.List(root));
        Assert.Equal(["Widgets/Card.cs"], SourceFiles.Filter(SourceFiles.List(root), "wid card"));
    }

    [Fact]
    public void TheCheckFindsSyntaxErrorsWithTheirLineAndColumn()
    {
        Assert.Empty(SourceFiles.Check("class A\n{\n    int x = 1;\n}\n"));

        SourceProblem problem = Assert.Single(SourceFiles.Check("class A\n{\n    int x = 1\n}\n"));
        Assert.Equal("CS1002", problem.Id);
        Assert.Equal(3, problem.Line);
        Assert.Equal(14, problem.Column);
        Assert.Equal((3, 14), SourceFiles.LineColumn("class A\n{\n    int x = 1\n}\n", problem.Position));
    }

    [Fact]
    public void AFileIsWrittenBackWithItsOwnLineEndingsAndByteOrderMark()
    {
        string path = Path.Combine(root, "Crlf.cs");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("class A\r\n{\r\n}\r\n")]);

        SourceFileText read = SourceFileText.Read(path);
        Assert.Equal("class A\n{\n}\n", read.Text);
        Assert.True(read.CrLf);
        Assert.True(read.ByteOrderMark);
        Assert.Equal(File.ReadAllBytes(path), read.Encode(read.Text));

        SourceFileText plain = new("x", CrLf: false, ByteOrderMark: false);
        Assert.Equal("a\nb"u8.ToArray(), plain.Encode("a\nb"));
    }

    [Fact]
    public void EnterKeepsTheLinesIndent() =>
        Assert.Equal("        ", SourceFiles.LeadingWhitespace("class A\n{\n        int x;", 22));

    private void Write(string relative, string text)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

public sealed class DesignerSourceEditorTests : IDisposable
{
    private const float Width = 1366;
    private const float Height = 768;
    private readonly string root = Path.Combine(Path.GetTempPath(), "sg-source-edit-" + Guid.NewGuid().ToString("N"));
    private readonly TestLayout layout = new();
    private double clock = 1;

    public DesignerSourceEditorTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "Widgets"));
        File.WriteAllText(Path.Combine(root, "Demo.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(root, "Widgets", "Card.cs"), "namespace Demo;\r\n\r\npublic sealed class Card\r\n{\r\n}\r\n");
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AFileOpensInTheCentreInPlaceOfThePreview()
    {
        using DesignerScene scene = OpenScene();
        scene.Activate("dock-tab:Source");
        ElementFrame panel = Present(scene);
        Assert.Contains(panel.Elements, e => e.Options.Interaction?.Action == "source-open:Widgets/Card.cs");

        scene.Activate("source-open:Widgets/Card.cs");
        ElementFrame frame = Present(scene);
        ArrangedElement editor = Assert.Single(frame.Elements, e => e.Id == DesignerScene.SourceEditorId);
        Assert.True(editor.Options.EditableText!.MultiLine);
        Assert.Equal("namespace Demo;\n\npublic sealed class Card\n{\n}\n", editor.Options.EditableText.Text);
        Assert.DoesNotContain(frame.Elements, e => e.Id == ScratchGround.Designer.Preview.PreviewComposer.ViewportElementId);

        scene.Activate("source-hide");
        ElementFrame preview = Present(scene);
        Assert.DoesNotContain(preview.Elements, e => e.Id == DesignerScene.SourceEditorId);
        Assert.Contains(preview.Elements, e => e.Id == ScratchGround.Designer.Preview.PreviewComposer.ViewportElementId);
        scene.Activate("source-show");
        Assert.Contains(Present(scene).Elements, e => e.Id == DesignerScene.SourceEditorId);
    }

    [Fact]
    public void TypingMarksTheFileUnsavedAndTheCheckRunsOnceTypingPauses()
    {
        using DesignerScene scene = OpenScene();
        scene.Activate("source-open:Widgets/Card.cs");
        ElementFrame frame = Present(scene);
        FocusEditorAtEnd(scene, frame);

        Type(scene, frame, "int");
        Assert.True(scene.IsSourceDirty);
        Assert.True(scene.HasActiveAnimations, "A check is waiting, so the host keeps drawing frames.");
        Assert.Empty(scene.SourceProblems);

        scene.AdvanceAnimations(10);
        scene.AdvanceAnimations(10.2);
        Assert.Empty(scene.SourceProblems);
        scene.AdvanceAnimations(10.6);
        Assert.NotEmpty(scene.SourceProblems);
        Assert.False(scene.HasActiveAnimations);

        scene.Activate("source-revert");
        Assert.False(scene.IsSourceDirty);
        Assert.Empty(scene.SourceProblems);
    }

    [Fact]
    public void EnterKeepsTheIndentAndWindowsEnterCharacterIsNotTypedTwice()
    {
        using DesignerScene scene = OpenScene();
        scene.Activate("source-open:Widgets/Card.cs");
        ElementFrame frame = Present(scene);
        scene.Activate("source-goto:0");
        FocusEditorAtEnd(scene, frame);
        Type(scene, frame, "    int x;");
        Send(scene, frame, new UiInputEvent(UiInputKind.KeyDown, frame, null, UiKey.Enter, 0, 0, Next()));
        Send(scene, frame, new UiInputEvent(UiInputKind.Text, frame, null, null, 0, 0, Next(), Text: "\r"));
        Type(scene, frame, "int y;");

        Assert.EndsWith("}\n    int x;\n    int y;", Assert.Single(Present(scene).Elements,
            e => e.Id == DesignerScene.SourceEditorId).Options.EditableText!.Text);
    }

    [Fact]
    public void SaveWritesTheFileInItsLineEndingsReloadsTheProjectAndTellsTheShell()
    {
        using DesignerScene scene = OpenScene();
        string? saved = null;
        scene.SourceFileSaved += path => saved = path;
        scene.Activate("source-open:Widgets/Card.cs");
        ElementFrame frame = Present(scene);
        FocusEditorAtEnd(scene, frame);
        Type(scene, frame, "// edited");

        Assert.True(scene.HandleInput(new UiInputEvent(UiInputKind.KeyDown, frame, null, UiKey.S, 0, 0, Next(), Control: true)));

        string path = Path.Combine(root, "Widgets", "Card.cs");
        Assert.Equal(Path.GetFullPath(path), saved);
        Assert.Equal("namespace Demo;\r\n\r\npublic sealed class Card\r\n{\r\n}\r\n// edited", File.ReadAllText(path));
        Assert.False(scene.IsSourceDirty);
        Assert.StartsWith("Saved 'Widgets/Card.cs'", scene.StatusMessage);
    }

    [Fact]
    public void AChangeOnDiskReplacesAnUnchangedFileButNotUnsavedEdits()
    {
        using DesignerScene scene = OpenScene();
        scene.Activate("source-open:Widgets/Card.cs");
        string path = Path.Combine(root, "Widgets", "Card.cs");

        File.WriteAllText(path, "class FromDisk {}\n");
        scene.Activate("project-refresh");
        ElementFrame frame = Present(scene);
        Assert.Equal("class FromDisk {}\n", Editor(frame).Options.EditableText!.Text);

        FocusEditorAtEnd(scene, frame);
        Type(scene, frame, "x");
        File.WriteAllText(path, "class Again {}\n");
        scene.Activate("project-refresh");
        Assert.Equal("class FromDisk {}\nx", Editor(Present(scene)).Options.EditableText!.Text);
        Assert.Contains("changed on disk", scene.StatusMessage);
    }

    [Fact]
    public void TheWheelScrollsALongFileAndTheScrollStaysOnTheNextFrames()
    {
        File.WriteAllText(Path.Combine(root, "Long.cs"),
            string.Join("\n", Enumerable.Range(1, 300).Select(i => $"// line {i}")));
        using DesignerScene scene = OpenScene();
        scene.Activate("source-open:Long.cs");
        ElementFrame frame = Present(scene);
        ArrangedElement editor = Editor(frame);

        Assert.True(scene.HandleInput(new UiInputEvent(UiInputKind.PointerWheel, frame, editor.Path, null,
            editor.Bounds.X + 10, editor.Bounds.Y + 10, Next(), WheelDelta: -360)));
        float scrolled = Editor(Present(scene)).Options.EditableText!.VerticalScroll;
        Assert.True(scrolled > 0, "The wheel scrolled down.");
        Assert.Equal(scrolled, Editor(Present(scene)).Options.EditableText!.VerticalScroll);
    }

    [Fact]
    public void AnotherFileWaitsUntilUnsavedEditsAreSavedOrReverted()
    {
        File.WriteAllText(Path.Combine(root, "Other.cs"), "class Other {}\n");
        using DesignerScene scene = OpenScene();
        scene.Activate("source-open:Widgets/Card.cs");
        ElementFrame frame = Present(scene);
        FocusEditorAtEnd(scene, frame);
        Type(scene, frame, "x");

        scene.Activate("source-open:Other.cs");
        Assert.Equal("Widgets/Card.cs", scene.OpenSourcePath);
        scene.Activate("source-revert");
        scene.Activate("source-open:Other.cs");
        Assert.Equal("Other.cs", scene.OpenSourcePath);
        scene.Activate("source-open:../Demo.csproj");
        Assert.Equal("Other.cs", scene.OpenSourcePath);
    }

    private DesignerScene OpenScene()
    {
        var scene = new DesignerScene();
        Assert.True(scene.OpenProject(Path.Combine(root, "Demo.csproj")));
        return scene;
    }

    private ElementFrame Present(DesignerScene scene)
    {
        using var arranger = new UiLayout(layout);
        var ui = new UiBuilder { Viewport = new UiViewport(Width, Height) };
        scene.Describe(ui, true, layout);
        return scene.PresentFrame(arranger.Arrange(ui.Complete(), Width, Height));
    }

    private static ArrangedElement Editor(ElementFrame frame) =>
        Assert.Single(frame.Elements, e => e.Id == DesignerScene.SourceEditorId);

    private void FocusEditorAtEnd(DesignerScene scene, ElementFrame frame)
    {
        ArrangedElement editor = Editor(frame);
        Send(scene, frame, new UiInputEvent(UiInputKind.PointerDown, frame, editor.Path, null,
            editor.Bounds.X + 4, editor.Bounds.Bottom - 4, Next()));
        Send(scene, frame, new UiInputEvent(UiInputKind.PointerUp, frame, editor.Path, null,
            editor.Bounds.X + 4, editor.Bounds.Bottom - 4, Next()));
        Assert.True(scene.HasFocusedTextEditor);
    }

    private void Type(DesignerScene scene, ElementFrame frame, string text) =>
        Send(scene, frame, new UiInputEvent(UiInputKind.Text, frame, null, null, 0, 0, Next(), Text: text));

    private static void Send(DesignerScene scene, ElementFrame frame, UiInputEvent input) => scene.HandleInput(input);

    private double Next() => clock += 0.7;

    private sealed class TestLayout : ITextEditorLayout
    {
        private const float CharacterWidth = 7;
        private const float RowHeight = 16;

        public TextSize Measure(string text, TextStyle style) => new(text.Length * CharacterWidth, RowHeight);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            string[] lines = text.Split('\n');
            return new(lines.Max(line => line.Length * CharacterWidth), lines.Length * RowHeight);
        }

        public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y) =>
            (text.Length, false);

        public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y) => text.Length;

        public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false)
        {
            string prefix = text[..Math.Clamp(index, 0, text.Length)];
            int row = prefix.Count(character => character == '\n');
            int lineStart = prefix.LastIndexOf('\n') + 1;
            return new((prefix.Length - lineStart) * CharacterWidth, row * RowHeight, RowHeight);
        }

        public (int Index, bool Trailing) VerticalCaretIndex(
            string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX) =>
            (Math.Clamp(index + (down ? 1 : -1), 0, text.Length), false);

        public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length) =>
            [new(start * CharacterWidth, 0, length * CharacterWidth, RowHeight)];

        public float MaxLineHeight(string text, TextStyle style, TextShape shape) => RowHeight;
    }
}
