using ScratchGround;

namespace ScratchGround.Browser.Palette;

public sealed class CommandPaletteState
{
    public const int MaxVisibleResults = 8;

    private static readonly TextStyle InputStyle = new("Segoe UI", 14f);

    private TextEditor editor = CreateEditor(string.Empty);
    private List<PaletteCommand> filteredCommands = [];
    private int selectedIndex;
    private bool caretVisible = true;
    private DrawRect overlayBounds;
    private DrawRect inputBounds;

    public bool IsOpen { get; private set; }

    public string Query => editor.Text;

    public int SelectedIndex => selectedIndex;

    public IReadOnlyList<PaletteCommand> FilteredCommands => filteredCommands;

    public DrawRect OverlayBounds => overlayBounds;

    public DrawRect InputBounds => inputBounds;

    public TextEditor Editor => editor;

    public bool CaretVisible => caretVisible;

    public void Open(string? initialQuery = null, bool selectAll = false, ITextEditorLayout? layout = null)
    {
        editor = CreateEditor(initialQuery ?? string.Empty);
        editor.SetFocused(true);
        if (selectAll && editor.Text.Length > 0)
        {
            editor.SelectAll();
        }

        if (layout is not null && inputBounds.Width > 0 && inputBounds.Height > 0)
        {
            editor.SetBounds(inputBounds, layout);
        }

        IsOpen = true;
        selectedIndex = 0;
        caretVisible = true;
    }

    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        editor.SetFocused(false);
        IsOpen = false;
        selectedIndex = 0;
    }

    public void UpdateBounds(DrawRect modalBounds, DrawRect editorBounds, ITextEditorLayout? layout)
    {
        overlayBounds = modalBounds;
        inputBounds = editorBounds;
        if (layout is not null && editorBounds.Width > 0 && editorBounds.Height > 0)
        {
            editor.SetBounds(editorBounds, layout);
        }
    }

    public void Refresh(
        BrowserSessionMode mode,
        IReadOnlyList<PaletteCommand> allCommands,
        Action<string> navigateAction)
    {
        string rawQuery = editor.Text.Trim();
        var scored = new List<(PaletteCommand Command, int Score)>();

        foreach (PaletteCommand command in allCommands)
        {
            if (mode == BrowserSessionMode.Minimal && !command.AvailableInMinimalMode)
            {
                continue;
            }

            if (rawQuery.Length == 0)
            {
                scored.Add((command, 100));
                continue;
            }

            int score = ScoreMatch(rawQuery, command.Title, command.Subtitle);
            if (score > 0)
            {
                scored.Add((command, score));
            }
        }

        scored.Sort((a, b) => b.Score.CompareTo(a.Score));
        var results = scored.Select(item => item.Command).ToList();

        if (TryExtractNavigationUrl(rawQuery, out string targetUrl))
        {
            results.Insert(0, new PaletteCommand(
                Id: "palette-go-url",
                Title: $"Go to {targetUrl}",
                Subtitle: "Navigate active tab",
                ShortcutHint: "Enter",
                AvailableInMinimalMode: true,
                Execute: () => navigateAction(targetUrl)));
        }

        filteredCommands = results;
        if (filteredCommands.Count == 0)
        {
            selectedIndex = 0;
        }
        else if (selectedIndex >= filteredCommands.Count)
        {
            selectedIndex = filteredCommands.Count - 1;
        }
    }

    public void MoveSelection(int delta)
    {
        if (filteredCommands.Count == 0)
        {
            selectedIndex = 0;
            return;
        }

        int count = filteredCommands.Count;
        selectedIndex = ((selectedIndex + delta) % count + count) % count;
    }

    public bool ExecuteSelected()
    {
        return ExecuteAt(selectedIndex);
    }

    public bool ExecuteAt(int index)
    {
        if (index < 0 || index >= filteredCommands.Count)
        {
            return false;
        }

        PaletteCommand chosen = filteredCommands[index];
        Close();
        chosen.Execute();
        return true;
    }

    public bool HandleInput(
        WindowsUiInputEvent input,
        ITextEditorLayout? layout,
        ITextClipboard? clipboard,
        Action refreshCommands)
    {
        if (!IsOpen)
        {
            return false;
        }

        switch (input.Kind)
        {
            case WindowsUiInputKind.CaretBlink:
                caretVisible = !caretVisible;
                return true;

            case WindowsUiInputKind.FocusLost:
                Close();
                return true;

            case WindowsUiInputKind.PointerDown:
            {
                double scale = input.Dpi > 0 ? input.Dpi / 96.0 : 1.0;
                float dipX = (float)(input.ClientX / scale);
                float dipY = (float)(input.ClientY / scale);

                if (overlayBounds.Width > 0 && overlayBounds.Height > 0 &&
                    (dipX < overlayBounds.X || dipX > overlayBounds.Right ||
                     dipY < overlayBounds.Y || dipY > overlayBounds.Bottom))
                {
                    Close();
                    return true;
                }

                if (layout is not null &&
                    inputBounds.Width > 0 && inputBounds.Height > 0 &&
                    dipX >= inputBounds.X && dipX <= inputBounds.Right &&
                    dipY >= inputBounds.Y && dipY <= inputBounds.Bottom)
                {
                    editor.PointerDown(dipX, dipY, input.TimeSeconds, layout);
                    caretVisible = true;
                    return true;
                }

                return false;
            }

            case WindowsUiInputKind.PointerMoved:
                if (layout is not null)
                {
                    double scale = input.Dpi > 0 ? input.Dpi / 96.0 : 1.0;
                    return editor.PointerMove((float)(input.ClientX / scale), (float)(input.ClientY / scale), layout);
                }

                return false;

            case WindowsUiInputKind.PointerUp:
                editor.PointerUp();
                return false;

            case WindowsUiInputKind.KeyDown:
                return HandleKeyDown(input, layout, clipboard, refreshCommands);

            case WindowsUiInputKind.Character:
                if (layout is not null && editor.Character(input.Character, layout))
                {
                    caretVisible = true;
                    selectedIndex = 0;
                    refreshCommands();
                    return true;
                }

                return true;

            default:
                return false;
        }
    }

    public static bool TryExtractNavigationUrl(string query, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(query))
        {
            return false;
        }

        string trimmed = query.Trim();
        if (trimmed.StartsWith("go ", StringComparison.OrdinalIgnoreCase))
        {
            string rest = trimmed[3..].Trim();
            if (rest.Length > 0)
            {
                normalizedUrl = BrowserLaunchOptions.NormalizeUrl(rest);
                return true;
            }

            return false;
        }

        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            normalizedUrl = trimmed;
            return true;
        }

        if (!trimmed.Contains(' ') &&
            (trimmed.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) ||
             (trimmed.Contains('.') && !trimmed.StartsWith('.') && !trimmed.EndsWith('.'))))
        {
            normalizedUrl = BrowserLaunchOptions.NormalizeUrl(trimmed);
            return true;
        }

        return false;
    }

    private bool HandleKeyDown(
        WindowsUiInputEvent input,
        ITextEditorLayout? layout,
        ITextClipboard? clipboard,
        Action refreshCommands)
    {
        if (input.Key is not { } key)
        {
            return true;
        }

        switch (key)
        {
            case WindowsUiKey.Escape:
                Close();
                return true;

            case WindowsUiKey.Up:
                MoveSelection(-1);
                return true;

            case WindowsUiKey.Down:
                MoveSelection(1);
                return true;

            case WindowsUiKey.Enter:
                ExecuteSelected();
                return true;

            default:
                if (layout is not null && TryMapEditorKey(key, out TextEditorKey editorKey))
                {
                    if (editor.KeyDown(editorKey, input.Control, input.Shift, layout, clipboard))
                    {
                        caretVisible = true;
                        selectedIndex = 0;
                        refreshCommands();
                    }
                }

                return true;
        }
    }

    private static int ScoreMatch(string query, string title, string? subtitle)
    {
        if (title.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return 300;
        }

        if (title.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return 220;
        }

        if (!string.IsNullOrEmpty(subtitle) && subtitle.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return 160;
        }

        if (IsSubsequence(query, title))
        {
            return 100;
        }

        if (!string.IsNullOrEmpty(subtitle) && IsSubsequence(query, subtitle))
        {
            return 60;
        }

        return 0;
    }

    private static bool IsSubsequence(string needle, string haystack)
    {
        int n = 0;
        for (int h = 0; h < haystack.Length && n < needle.Length; h++)
        {
            if (char.ToLowerInvariant(haystack[h]) == char.ToLowerInvariant(needle[n]))
            {
                n++;
            }
        }

        return n == needle.Length;
    }

    private static bool TryMapEditorKey(WindowsUiKey key, out TextEditorKey editorKey)
    {
        switch (key)
        {
            case WindowsUiKey.A: editorKey = TextEditorKey.A; return true;
            case WindowsUiKey.C: editorKey = TextEditorKey.C; return true;
            case WindowsUiKey.X: editorKey = TextEditorKey.X; return true;
            case WindowsUiKey.V: editorKey = TextEditorKey.V; return true;
            case WindowsUiKey.Z: editorKey = TextEditorKey.Z; return true;
            case WindowsUiKey.Y: editorKey = TextEditorKey.Y; return true;
            case WindowsUiKey.Left: editorKey = TextEditorKey.Left; return true;
            case WindowsUiKey.Right: editorKey = TextEditorKey.Right; return true;
            case WindowsUiKey.Home: editorKey = TextEditorKey.Home; return true;
            case WindowsUiKey.End: editorKey = TextEditorKey.End; return true;
            case WindowsUiKey.Backspace: editorKey = TextEditorKey.Backspace; return true;
            case WindowsUiKey.Delete: editorKey = TextEditorKey.Delete; return true;
            default:
                editorKey = default;
                return false;
        }
    }

    private static TextEditor CreateEditor(string initialText)
    {
        return new TextEditor(
            initialText,
            InputStyle,
            multiLine: false,
            appearance: TextEditorAppearance.Default with
            {
                BackgroundColor = new DrawColor(0.09f, 0.10f, 0.14f),
                BorderColor = new DrawColor(0.24f, 0.28f, 0.36f),
                FocusBorderColor = new DrawColor(0.38f, 0.64f, 0.96f),
                CornerRadius = 6f,
                HorizontalInset = 10f,
                VerticalInset = 6f
            });
    }
}
