using System.Globalization;
using System.Text;
using ScratchGround.Browser.Diagnostics;
using Starling.Css.Cascade;
using Starling.Css.Selectors;
using Starling.Dom;
using Starling.Dom.Events;
using Starling.Engine;
using Starling.Layout.Box;

namespace ScratchGround.Browser.Engine;

public sealed partial class StarlingPageHost
{
    private const double SelectionDragThresholdCssPx = 3.0;

    private static readonly EventInit BoundaryInit = new(Bubbles: true, Cancelable: true, Composed: true);

    private Element? _hoverStyleTarget;
    private readonly Dictionary<Box, ComputedStyle> _hoverPaintStyles = [];
    private (double X, double Y, int ScrollVersion)? _lastPointerHit;
    private readonly Dictionary<MouseButton, Element> _pressTargets = [];
    private ushort _heldButtons;
    private bool _preventMouseEvents;

    // Text selection state
    private LaidOutPage? _cachedFragmentPage;
    private int _cachedFragmentVersion = -1;
    private IReadOnlyList<BoxHitTester.PlacedFragment>? _cachedFragments;
    private SelectionModel.Caret? _selectionAnchor;
    private SelectionModel.Caret? _selectionFocus;
    private bool _isTrackingSelectionDrag;
    private bool _selectionDragCommitted;
    private double _selectionDragStartX;
    private double _selectionDragStartY;
    private IReadOnlyList<BrowserSelectionRect> _selectionRects = [];
    private string? _selectedText;

    private void ResetInteractionStateForNewPage()
    {
        _hoverStyleTarget = null;
        _hoverPaintStyles.Clear();
        _lastPointerHit = null;
        _pressTargets.Clear();
        _heldButtons = 0;
        _preventMouseEvents = false;
        ClearSelectionCore();
        InvalidateFragmentCache();
    }

    private void InvalidateFragmentCache()
    {
        _cachedFragmentPage = null;
        _cachedFragmentVersion = -1;
        _cachedFragments = null;
    }

    private IReadOnlyList<BoxHitTester.PlacedFragment> GetPlacedFragments(LaidOutPage page)
    {
        if (ReferenceEquals(_cachedFragmentPage, page) &&
            _cachedFragmentVersion == page.DisplayListVersion &&
            _cachedFragments is not null)
        {
            return _cachedFragments;
        }

        _cachedFragments = BoxHitTester.CollectFragments(page.Root);
        _cachedFragmentPage = page;
        _cachedFragmentVersion = page.DisplayListVersion;
        return _cachedFragments;
    }

    private void ClearSelectionCore()
    {
        _selectionAnchor = null;
        _selectionFocus = null;
        _isTrackingSelectionDrag = false;
        _selectionDragCommitted = false;
        _selectionRects = [];
        _selectedText = null;
    }

    private void RefreshSelectionRectsForScroll()
    {
        if (_page is null || _selectionAnchor is null || _selectionFocus is null)
        {
            return;
        }

        IReadOnlyList<BoxHitTester.PlacedFragment> fragments = GetPlacedFragments(_page);
        if (fragments.Count == 0)
        {
            ClearSelectionCore();
            return;
        }

        var range = new SelectionModel.Range(_selectionAnchor.Value, _selectionFocus.Value);
        var scroll = _page.ScrollState.Root;
        IReadOnlyList<SelectionModel.HighlightRect> docRects = SelectionModel.RectsFor(fragments, range);
        if (docRects.Count == 0)
        {
            _selectionRects = [];
            _selectedText = null;
            return;
        }

        var viewportRects = new BrowserSelectionRect[docRects.Count];
        for (int i = 0; i < docRects.Count; i++)
        {
            SelectionModel.HighlightRect r = docRects[i];
            viewportRects[i] = new BrowserSelectionRect(
                (float)(r.X - scroll.OffsetX),
                (float)(r.Y - scroll.OffsetY),
                (float)r.Width,
                (float)r.Height);
        }

        _selectionRects = viewportRects;
        _selectedText = SelectionModel.TextFor(fragments, range);
    }

    public Task<BrowserPageState> ScrollToAsync(double x, double y, CancellationToken ct)
        => StateAsync(() =>
        {
            if (_page is null)
            {
                return BuildState();
            }

            ValidatePoint(x, y);
            _page.ScrollState.WriteRoot(x, y);
            RefreshSelectionRectsForScroll();
            return BuildState();
        }, ct);

    public Task<BrowserPageState> ScrollAsync(double x, double y, double deltaX, double deltaY, CancellationToken ct)
        => StateAsync(() =>
        {
            if (_page is null)
            {
                return BuildState();
            }

            ValidatePoint(x, y);
            ValidatePoint(deltaX, deltaY);
            if (!ScrollController.TryScroll(_page.ScrollState, Hit(x, y).Box, deltaX, deltaY, precise: true))
            {
                var root = _page.ScrollState.Root;
                _page.ScrollState.WriteRoot(root.OffsetX + deltaX, root.OffsetY + deltaY);
            }

            RefreshSelectionRectsForScroll();
            return BuildState();
        }, ct);

    public Task<BrowserPageState> MoveAsync(double x, double y, CancellationToken ct)
        => StateAsync(() =>
        {
            if (_page is null)
            {
                return BuildState();
            }

            ProcessPendingPointerCapture();
            UpdateHoverTarget(x, y);

            if ((_page.Document.PointerCapture.CaptureTarget ?? _page.Style.InteractionContext?.HoveredElement) is { } target)
            {
                var input = new PointerInput(x, y, MouseButton.Primary, false, false, false, false);
                DispatchPointerMove(target, input, button: -1);
            }

            if (_isTrackingSelectionDrag && (_heldButtons & 1) != 0)
            {
                UpdateDragSelection(x, y);
            }

            RelayoutIfNeeded();
            return BuildState();
        }, ct);

    public Task<BrowserPageState> MouseDownAsync(
        double x,
        double y,
        int button,
        bool shift,
        bool ctrl,
        bool alt,
        CancellationToken ct)
        => StateAsync(() =>
        {
            if (_page is null)
            {
                return BuildState();
            }

            MouseButton mouseButton = MapMouseButton(button);
            var pointer = new PointerInput(x, y, mouseButton, shift, ctrl, alt, Meta: false);
            BoxHitTester.HitResult hit = Hit(x, y);
            Element? target = Target(hit.Box);

            if (mouseButton == MouseButton.Primary)
            {
                BeginSelectionTracking(x, y, target);
            }

            Press(target is null || target.HasAttribute("disabled") ? null : target, pointer);
            RelayoutIfNeeded();
            return BuildState();
        }, ct);

    public Task<BrowserPageResult> MouseUpAsync(
        double x,
        double y,
        int button,
        bool shift,
        bool ctrl,
        bool alt,
        CancellationToken ct)
        => RunAsync(async () =>
        {
            if (_page is null)
            {
                return BrowserPageResult.Ok(BuildState());
            }

            MouseButton mouseButton = MapMouseButton(button);
            var pointer = new PointerInput(x, y, mouseButton, shift, ctrl, alt, Meta: false);
            BoxHitTester.HitResult hit = Hit(x, y);
            Element? target = Target(hit.Box);

            bool suppressClickForSelection = false;
            if (mouseButton == MouseButton.Primary)
            {
                suppressClickForSelection = _selectionDragCommitted;
                if (!_selectionDragCommitted)
                {
                    ClearSelectionCore();
                }

                _isTrackingSelectionDrag = false;
            }

            return await ReleaseAsync(
                hit,
                target is null || target.HasAttribute("disabled") ? null : target,
                pointer,
                suppressClickForSelection,
                ct).ConfigureAwait(false);
        }, ct);

    public Task<BrowserPageState> TypeTextAsync(string text, CancellationToken ct)
        => StateAsync(() =>
        {
            if (_page is null || string.IsNullOrEmpty(text))
            {
                return BuildState();
            }

            Document document = _page.Document;
            if (document.FocusedElement is not Element focused || !HtmlFormControls.IsTextControl(focused))
            {
                BrowserDiagnostics.LogWarning(
                    "Browser.Input",
                    $"TypeText ignored for text control: focused={document.FocusedElement?.LocalName ?? "<none>"}");
            }

            for (int index = 0; index < text.Length;)
            {
                int length = char.IsSurrogatePair(text, index) ? 2 : 1;
                string character = text.Substring(index, length);
                index += length;
                var key = new KeyInput(character, Shift: false, Ctrl: false, Alt: false, Meta: false);
                var (target, cancelled) = KeyDown(document, key);
                if (!cancelled && target is Element control && HtmlFormControls.IsTextControl(control))
                {
                    EditText(control, character, "insertText");
                }

                Dispatch(target, key.Create("keyup"));
            }

            RelayoutIfNeeded();
            return BuildState();
        }, ct);

    public Task<BrowserPageState> PressKeyAsync(string key, bool shift, bool ctrl, bool alt, CancellationToken ct)
        => RunAsync(async () =>
        {
            if (_page is null || string.IsNullOrEmpty(key))
            {
                return BuildState();
            }

            if (key == "Escape" && _selectionRects.Count > 0)
            {
                ClearSelectionCore();
            }

            LaidOutPage page = _page;
            var input = new KeyInput(key, shift, ctrl, alt, Meta: false);
            var (target, cancelled) = KeyDown(page.Document, input);
            Element? formToSubmit = null;
            if (!cancelled && target is Element el && HtmlFormControls.IsTextControl(el) && !ctrl && !alt)
            {
                if (key == "Backspace")
                {
                    EditText(el, string.Empty, "deleteContentBackward");
                }
                else if (key == "Delete")
                {
                    EditText(el, string.Empty, "deleteContentForward");
                }
                else if (key.Length == 1 || (key.Length == 2 && char.IsSurrogatePair(key, 0)))
                {
                    EditText(el, key, "insertText");
                }
                else if (key == "Enter" && el.LocalName == "textarea")
                {
                    EditText(el, "\n", "insertLineBreak");
                }
                else if (key == "Enter" && el.LocalName == "input")
                {
                    formToSubmit = FindEnclosingForm(el);
                }
            }

            if (!cancelled && key == "Tab" && !ctrl && !alt)
            {
                MoveFocus(page.Document, backward: shift);
            }
            else if (!cancelled && alt && shift && !ctrl)
            {
                HtmlAccessKeys.Trigger(page.Document, key);
            }

            Dispatch(target, input.Create("keyup"));

            if (formToSubmit is not null)
            {
                _ = await SubmitFormAsync(formToSubmit, submitter: null, ct).ConfigureAwait(false);
                return BuildState();
            }

            RelayoutIfNeeded();
            return BuildState();
        }, ct);

    private void BeginSelectionTracking(double x, double y, Element? target)
    {
        ClearSelectionCore();

        // Don't start page-text selection when pressing directly inside a form control.
        if (target is not null && HtmlFormControls.IsFormControl(target))
        {
            return;
        }

        LaidOutPage page = RequirePage();
        IReadOnlyList<BoxHitTester.PlacedFragment> fragments = GetPlacedFragments(page);
        if (fragments.Count == 0)
        {
            return;
        }

        var scroll = page.ScrollState.Root;
        SelectionModel.Caret? anchor = SelectionModel.CaretFromPoint(fragments, x + scroll.OffsetX, y + scroll.OffsetY);
        if (anchor is null)
        {
            return;
        }

        _selectionAnchor = anchor;
        _selectionFocus = anchor;
        _selectionDragStartX = x;
        _selectionDragStartY = y;
        _isTrackingSelectionDrag = true;
        _selectionDragCommitted = false;
    }

    private void UpdateDragSelection(double x, double y)
    {
        if (_page is null || _selectionAnchor is null)
        {
            return;
        }

        if (!_selectionDragCommitted)
        {
            double dx = x - _selectionDragStartX;
            double dy = y - _selectionDragStartY;
            if ((dx * dx + dy * dy) < SelectionDragThresholdCssPx * SelectionDragThresholdCssPx)
            {
                return;
            }

            _selectionDragCommitted = true;
        }

        IReadOnlyList<BoxHitTester.PlacedFragment> fragments = GetPlacedFragments(_page);
        if (fragments.Count == 0)
        {
            return;
        }

        var scroll = _page.ScrollState.Root;
        SelectionModel.Caret? focus = SelectionModel.CaretFromPoint(fragments, x + scroll.OffsetX, y + scroll.OffsetY);
        if (focus is null)
        {
            return;
        }

        _selectionFocus = focus;
        RefreshSelectionRectsForScroll();
    }

    private bool UpdateHoverTarget(double x, double y)
    {
        Element? target = Target(Hit(x, y).Box);
        LaidOutPage page = RequirePage();
        _lastPointerHit = (x, y, page.ScrollState.OffsetVersion);
        Element? previous = page.Style.InteractionContext?.HoveredElement;
        if (target == previous)
        {
            return false;
        }

        DispatchBoundaryEvents(previous, target, new PointerInput(x, y, MouseButton.Primary, false, false, false, false));
        page.Style.InteractionContext = new SelectorMatchContext
        {
            HoveredElement = target,
            FocusedElement = page.Document.FocusedElement,
        };
        _hoverStyleTarget = page.Style.HoverStyleTarget(target);
        return true;
    }

    private void DispatchBoundaryEvents(Element? previous, Element? target, PointerInput input)
    {
        List<Element> left = previous is null ? [] : ExclusiveAncestors(previous, target);
        List<Element> entered = target is null ? [] : ExclusiveAncestors(target, previous);
        entered.Reverse();

        if (previous is not null)
        {
            Dispatch(previous, input.Pointer("pointerout", -1, _heldButtons, BoundaryInit, target));
            foreach (Element element in left)
            {
                Dispatch(element, input.Pointer("pointerleave", -1, _heldButtons, default, target));
            }

            Dispatch(previous, input.Mouse("mouseout", 0, _heldButtons, BoundaryInit, target));
            foreach (Element element in left)
            {
                Dispatch(element, input.Mouse("mouseleave", 0, _heldButtons, default, target));
            }
        }

        if (target is not null)
        {
            Dispatch(target, input.Pointer("pointerover", -1, _heldButtons, BoundaryInit, previous));
            foreach (Element element in entered)
            {
                Dispatch(element, input.Pointer("pointerenter", -1, _heldButtons, default, previous));
            }

            Dispatch(target, input.Mouse("mouseover", 0, _heldButtons, BoundaryInit, previous));
            foreach (Element element in entered)
            {
                Dispatch(element, input.Mouse("mouseenter", 0, _heldButtons, default, previous));
            }
        }
    }

    private static List<Element> ExclusiveAncestors(Element element, Element? other)
    {
        var list = new List<Element>();
        for (Node? node = element; node is Element current; node = node.ParentNode)
        {
            if (other is not null && current.Contains(other))
            {
                break;
            }

            list.Add(current);
        }

        return list;
    }

    private bool TryRepaintHover(LaidOutPage page, Element? target)
    {
        if (target is null)
        {
            return true;
        }

        if (FindBox(page.Root) is not InlineBox { IsInlineSplitPiece: false, Style: { } original, Children.Count: > 0 } box)
        {
            return false;
        }

        foreach (Box child in box.Children)
        {
            if (child is not TextBox { TextNode: { } text } || text.ParentElement != target || child.Style != original)
            {
                return false;
            }
        }

        if (page.Style.ComputeHoverDecoration(target, original, _frameTimeMs) is not { } decoration)
        {
            return false;
        }

        if (ReferenceEquals(decoration, original))
        {
            _hoverPaintStyles.Remove(box);
        }
        else
        {
            _hoverPaintStyles[box] = decoration;
        }

        return true;

        Box? FindBox(Box current)
        {
            if (current.Element == target)
            {
                return current;
            }

            foreach (Box child in current.Children)
            {
                if (FindBox(child) is { } found)
                {
                    return found;
                }
            }

            return null;
        }
    }

    private ComputedStyle? HoverPaintStyle(Box box)
        => _hoverPaintStyles.GetValueOrDefault(box is TextBox { Parent: { } parent } ? parent : box);

    private void Press(Element? hit, PointerInput pointer)
    {
        Document document = RequirePage().Document;
        Element? rawHit = hit;
        hit = OutsideInert(document, hit);
        ushort mask = ButtonMask(pointer.Button);
        bool first = _heldButtons == 0;
        _heldButtons |= mask;
        document.PointerCapture.SetButtonsActive(true);
        ProcessPendingPointerCapture();
        if ((document.PointerCapture.CaptureTarget ?? hit) is not { } target)
        {
            return;
        }

        _pressTargets[pointer.Button] = target;
        if (first)
        {
            PointerEvent down = pointer.Pointer("pointerdown", (short)pointer.Button, _heldButtons, BoundaryInit, null);
            Dispatch(target, down);
            _preventMouseEvents = down.DefaultPrevented;
            HtmlPopover.LightDismiss(document, target, pointerDown: true);
            HtmlDialog.LightDismiss(document, rawHit, pointerDown: true);
        }
        else
        {
            DispatchPointerMove(target, pointer, (short)pointer.Button, mouse: false);
        }

        MouseEvent mouseDown = pointer.Mouse("mousedown", (short)pointer.Button, _heldButtons, BoundaryInit, null);
        if (!_preventMouseEvents)
        {
            Dispatch(target, mouseDown);
        }

        if (!mouseDown.DefaultPrevented && pointer.Button == MouseButton.Primary)
        {
            if (FindFocusableTarget(document, target) is { } focusable)
            {
                Focus(focusable);
            }
        }

        if (pointer.Button == MouseButton.Secondary)
        {
            Dispatch(target, pointer.Pointer("contextmenu", (short)pointer.Button, _heldButtons, BoundaryInit, null));
        }
    }

    private static Element? FindFocusableTarget(Document document, Element target)
    {
        for (Node? node = target; node is Element current; node = node.ParentNode)
        {
            if (current.HasAttribute("disabled"))
            {
                return null;
            }

            if (HtmlFormControls.IsFormControl(current) || current.HasAttribute("tabindex"))
            {
                return current;
            }

            if (current.LocalName == "label")
            {
                if (current.GetAttribute("for") is { Length: > 0 } forId)
                {
                    Element? labeled = document.DescendantElements()
                        .FirstOrDefault(e => string.Equals(e.Id, forId, StringComparison.Ordinal));
                    if (labeled is not null && HtmlFormControls.IsFormControl(labeled))
                    {
                        return labeled;
                    }
                }

                Element? nested = current.DescendantElements().FirstOrDefault(HtmlFormControls.IsFormControl);
                if (nested is not null)
                {
                    return nested;
                }
            }
        }

        return null;
    }

    private async Task<BrowserPageResult> ReleaseAsync(
        BoxHitTester.HitResult hitResult,
        Element? hit,
        PointerInput pointer,
        bool suppressClickForSelection,
        CancellationToken ct)
    {
        Document document = RequirePage().Document;
        Element? rawHit = hit;
        hit = OutsideInert(document, hit);
        _heldButtons &= (ushort)~ButtonMask(pointer.Button);
        bool last = _heldButtons == 0;
        _pressTargets.Remove(pointer.Button, out Element? pressed);
        ProcessPendingPointerCapture();
        Element? captured = document.PointerCapture.CaptureTarget;
        Element? clickTarget = null;

        if ((captured ?? hit) is { } target)
        {
            if (last)
            {
                Dispatch(target, pointer.Pointer("pointerup", (short)pointer.Button, 0, BoundaryInit, null));
                HtmlPopover.LightDismiss(document, target, pointerDown: false);
                HtmlDialog.LightDismiss(document, rawHit, pointerDown: false);
            }
            else
            {
                DispatchPointerMove(target, pointer, (short)pointer.Button, mouse: false);
            }

            if (!_preventMouseEvents)
            {
                Dispatch(target, pointer.Mouse("mouseup", (short)pointer.Button, _heldButtons, BoundaryInit, null));
            }

            clickTarget = captured ?? (target == pressed ? target : null);
        }

        if (last)
        {
            document.PointerCapture.SetButtonsActive(false);
            document.PointerCapture.ReleaseImplicitly();
            ProcessPendingPointerCapture();
            _preventMouseEvents = false;
        }

        string? linkNavigationUrl = null;
        Element? submitForm = null;
        Element? submitter = null;
        if (clickTarget is not null && !suppressClickForSelection)
        {
            if (pointer.Button != MouseButton.Primary)
            {
                Dispatch(clickTarget, pointer.Pointer("auxclick", (short)pointer.Button, _heldButtons, BoundaryInit, null));
            }
            else
            {
                PointerEvent clickEvent = pointer.Pointer("click", (short)pointer.Button, _heldButtons, BoundaryInit, null);
                Dispatch(clickTarget, clickEvent);
                if (!clickEvent.DefaultPrevented)
                {
                    linkNavigationUrl = TryResolveLinkHref(hitResult.Box, clickTarget);
                    if (linkNavigationUrl is null && TryFindSubmitButton(clickTarget) is { } btn &&
                        FindEnclosingForm(btn) is { } form)
                    {
                        submitForm = form;
                        submitter = btn;
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(linkNavigationUrl))
        {
            return await LoadInteractiveAsync(
                $"link {linkNavigationUrl}",
                onFirstPaint => _session.NavigateInteractiveAsync(linkNavigationUrl, _options, ct, onFirstPaint),
                ct).ConfigureAwait(false);
        }

        if (submitForm is not null)
        {
            return await SubmitFormAsync(submitForm, submitter, ct).ConfigureAwait(false);
        }

        RelayoutIfNeeded();
        return BrowserPageResult.Ok(BuildState());
    }

    private static Element? FindEnclosingForm(Element element)
    {
        for (Node? node = element; node is Element el; node = node.ParentNode)
        {
            if (el.LocalName == "form")
            {
                return el;
            }
        }

        return null;
    }

    private static Element? TryFindSubmitButton(Element target)
    {
        for (Node? node = target; node is Element el; node = node.ParentNode)
        {
            if (el.LocalName == "button")
            {
                string type = el.GetAttribute("type")?.Trim().ToLowerInvariant() ?? "submit";
                return type is "" or "submit" ? el : null;
            }

            if (el.LocalName == "input")
            {
                string type = HtmlFormControls.InputType(el);
                return type.Equals("submit", StringComparison.OrdinalIgnoreCase) ||
                       type.Equals("image", StringComparison.OrdinalIgnoreCase)
                    ? el
                    : null;
            }
        }

        return null;
    }

    private async Task<BrowserPageResult> SubmitFormAsync(Element form, Element? submitter, CancellationToken ct)
    {
        string rawAction = form.GetAttribute("action")?.Trim() ?? string.Empty;
        string? actionUrl = ResolveRelativeUrl(string.IsNullOrEmpty(rawAction) ? (_session.History.Current ?? string.Empty) : rawAction);
        if (string.IsNullOrEmpty(actionUrl))
        {
            return BrowserPageResult.Ok(BuildState());
        }

        string method = form.GetAttribute("method")?.Trim().ToLowerInvariant() ?? "get";
        var pairs = new List<string>();
        foreach (Element el in form.DescendantElements())
        {
            if (el.HasAttribute("disabled"))
            {
                continue;
            }

            string? name = el.GetAttribute("name");
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            if (el.LocalName == "input")
            {
                string type = HtmlFormControls.InputType(el).ToLowerInvariant();
                if (type is "submit" or "button" or "reset" or "image")
                {
                    if (!ReferenceEquals(el, submitter))
                    {
                        continue;
                    }
                }
                else if (type is "checkbox" or "radio" && !HtmlFormControls.Checked(el))
                {
                    continue;
                }

                string val = HtmlFormControls.Value(el);
                pairs.Add($"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(val)}");
            }
            else if (el.LocalName is "textarea" or "select")
            {
                string val = HtmlFormControls.Value(el);
                pairs.Add($"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(val)}");
            }
            else if (el.LocalName == "button" && ReferenceEquals(el, submitter))
            {
                string val = el.GetAttribute("value") ?? string.Empty;
                pairs.Add($"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(val)}");
            }
        }

        string encoded = string.Join('&', pairs);
        if (method == "post")
        {
            var post = new FormPost(Encoding.UTF8.GetBytes(encoded), "application/x-www-form-urlencoded");
            return await LoadInteractiveAsync(
                $"post {actionUrl}",
                onFirstPaint => _session.PostInteractiveAsync(actionUrl, post, _options, onFirstPaint, ct),
                ct).ConfigureAwait(false);
        }

        var builder = new UriBuilder(actionUrl) { Query = encoded };
        string targetUrl = builder.Uri.AbsoluteUri;
        return await LoadInteractiveAsync(
            $"form-get {targetUrl}",
            onFirstPaint => _session.NavigateInteractiveAsync(targetUrl, _options, ct, onFirstPaint),
            ct).ConfigureAwait(false);
    }

    private string? ResolveRelativeUrl(string href)
    {
        if (string.IsNullOrWhiteSpace(href))
        {
            return null;
        }

        if (Uri.TryCreate(href, UriKind.Absolute, out Uri? abs))
        {
            return abs.AbsoluteUri;
        }

        if (!string.IsNullOrEmpty(_session.History.Current) &&
            Uri.TryCreate(_session.History.Current, UriKind.Absolute, out Uri? baseUri) &&
            Uri.TryCreate(baseUri, href, out Uri? resolved))
        {
            return resolved.AbsoluteUri;
        }

        return null;
    }

    private string? TryResolveLinkHref(Box? hitBox, Element clickTarget)
    {
        Element? anchor = hitBox is not null ? BoxHitTester.FindLinkAnchor(hitBox) : null;
        if (anchor is null)
        {
            for (Node? node = clickTarget; node is Element el; node = node.ParentNode)
            {
                if (el.LocalName == "a" && el.HasAttribute("href"))
                {
                    anchor = el;
                    break;
                }
            }
        }

        string? href = anchor?.GetAttribute("href")?.Trim();
        if (string.IsNullOrEmpty(href) || href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (Uri.TryCreate(href, UriKind.Absolute, out Uri? abs))
        {
            return abs.AbsoluteUri;
        }

        if (!string.IsNullOrEmpty(_session.History.Current) &&
            Uri.TryCreate(_session.History.Current, UriKind.Absolute, out Uri? baseUri) &&
            Uri.TryCreate(baseUri, href, out Uri? resolved))
        {
            return resolved.AbsoluteUri;
        }

        return null;
    }

    private (EventTarget Target, bool Cancelled) KeyDown(Document document, KeyInput key)
    {
        EventTarget target = KeyTarget(document);
        KeyboardEvent down = key.Create("keydown");
        Dispatch(target, down);
        if (key.Key == "Escape" && !down.DefaultPrevented)
        {
            _ = HtmlPopover.CloseRequest(document) || HtmlDialog.CloseRequest(document);
        }

        return (target, down.DefaultPrevented);
    }

    private static Element? OutsideInert(Document document, Element? hit) =>
        hit is not null && HtmlDialog.IsInert(hit) ? HtmlDialog.BlockingDialog(document) : hit;

    private static EventTarget KeyTarget(Document document)
        => document.FocusedElement ?? document.Body ?? (EventTarget)document;

    private void DispatchPointerMove(Element target, PointerInput pointer, short button, bool mouse = true)
    {
        PointerEvent coalesced = pointer.Pointer("pointermove", button, _heldButtons, BoundaryInit, null);
        Dispatch(target, pointer.Pointer("pointermove", button, _heldButtons, BoundaryInit, null, [coalesced]));
        if (mouse && !_preventMouseEvents)
        {
            Dispatch(target, pointer.Mouse("mousemove", 0, _heldButtons, BoundaryInit, null));
        }
    }

    private void ProcessPendingPointerCapture()
    {
        Document document = RequirePage().Document;
        foreach (var (target, type) in document.PointerCapture.ProcessPending(document))
        {
            Dispatch(target, new PointerEvent(type, new EventInit(Bubbles: true, Composed: true))
            {
                PointerId = PointerEvent.MousePointerId,
                PointerType = "mouse",
                IsPrimary = true,
                Buttons = _heldButtons,
                View = document.WindowTarget,
            });
        }
    }

    private void MoveFocus(Document document, bool backward)
    {
        List<Element> order = document.DescendantElements()
            .Select(el => (Element: el, Index: TabIndex(el)))
            .Where(entry => entry.Index >= 0 && !HtmlDialog.IsInert(entry.Element))
            .OrderBy(entry => entry.Index == 0 ? int.MaxValue : entry.Index)
            .Select(entry => entry.Element)
            .ToList();
        if (order.Count == 0)
        {
            return;
        }

        int current = document.FocusedElement is { } focused ? order.IndexOf(focused) : -1;
        int next = current < 0
            ? (backward ? order.Count - 1 : 0)
            : (current + (backward ? order.Count - 1 : 1)) % order.Count;
        Focus(order[next]);
    }

    private static int TabIndex(Element element)
    {
        if (element.HasAttribute("disabled") ||
            (element.LocalName == "input" &&
             HtmlFormControls.InputType(element).Equals("hidden", StringComparison.OrdinalIgnoreCase)))
        {
            return -1;
        }

        if (element.GetAttribute("tabindex") is { } attribute &&
            int.TryParse(
                attribute,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                CultureInfo.InvariantCulture,
                out int index))
        {
            return index < 0 ? -1 : index;
        }

        bool focusable = element.LocalName switch
        {
            "a" => element.HasAttribute("href"),
            "button" or "input" or "select" or "textarea" => true,
            _ => false,
        };
        return focusable ? 0 : -1;
    }

    private void Focus(Element target)
    {
        Document doc = RequirePage().Document;
        if (target.HasAttribute("disabled") || doc.FocusedElement == target || HtmlDialog.IsInert(target))
        {
            return;
        }

        Element? old = doc.FocusedElement;
        doc.FocusedElement = target;
        if (old is not null)
        {
            Dispatch(old, new FocusEvent("blur") { RelatedTarget = target });
            Dispatch(old, new FocusEvent("focusout", new EventInit(Bubbles: true)) { RelatedTarget = target });
        }

        if (HtmlFormControls.IsTextControl(target))
        {
            int end = HtmlFormControls.Value(target).Length;
            HtmlFormControls.SetSelectionRange(target, end, end, "none");
        }

        Dispatch(target, new FocusEvent("focus") { RelatedTarget = old });
        Dispatch(target, new FocusEvent("focusin", new EventInit(Bubbles: true)) { RelatedTarget = old });
    }

    private void EditText(Element target, string text, string inputType)
    {
        if (target.HasAttribute("readonly") || target.HasAttribute("disabled"))
        {
            return;
        }

        var before = new InputEvent("beforeinput", new EventInit(Bubbles: true, Cancelable: true))
        {
            Data = text.Length == 0 ? null : text,
            InputType = inputType,
        };
        Dispatch(target, before);
        if (before.DefaultPrevented)
        {
            return;
        }

        string value = HtmlFormControls.Value(target);
        int start = Math.Clamp(target.SelectionStart, 0, value.Length);
        int end = Math.Clamp(target.SelectionEnd, start, value.Length);
        if (start == end && inputType == "deleteContentBackward" && start > 0)
        {
            start--;
            if (start > 0 && char.IsLowSurrogate(value[start]) && char.IsHighSurrogate(value[start - 1]))
            {
                start--;
            }
        }
        else if (start == end && inputType == "deleteContentForward" && end < value.Length)
        {
            end++;
            if (end < value.Length && char.IsHighSurrogate(value[end - 1]) && char.IsLowSurrogate(value[end]))
            {
                end++;
            }
        }

        HtmlFormControls.SetValueFromUser(target, string.Concat(value.AsSpan(0, start), text, value.AsSpan(end)));
        HtmlFormControls.SetSelectionRange(target, start + text.Length, start + text.Length, "none");
        _domMutationGeneration++;
        Dispatch(target, new InputEvent("input", new EventInit(Bubbles: true))
        {
            Data = before.Data,
            InputType = inputType,
        });
    }

    private void Dispatch(EventTarget target, Event evt)
    {
        if (RequirePage().Scripting is { } scripting)
        {
            scripting.DispatchEvent(target, evt);
        }
        else
        {
            target.DispatchEvent(evt);
        }
    }

    private BoxHitTester.HitResult Hit(double x, double y)
    {
        ValidatePoint(x, y);
        LaidOutPage page = RequirePage();
        var scroll = page.ScrollState.Root;
        return BoxHitTester.HitTest(
            page.Root,
            x + scroll.OffsetX,
            y + scroll.OffsetY,
            scroll.OffsetX,
            scroll.OffsetY,
            page.ScrollOffsetLookup,
            page.StickyShiftLookup);
    }

    private static Element? Target(Box? box)
    {
        for (; box is not null; box = box.Parent)
        {
            if (box.Element is { } element)
            {
                return element;
            }
        }

        return null;
    }

    private static MouseButton MapMouseButton(int button) => button switch
    {
        1 => MouseButton.Auxiliary,
        2 => MouseButton.Secondary,
        _ => MouseButton.Primary,
    };

    private static ushort ButtonMask(MouseButton button) => button switch
    {
        MouseButton.Primary => 1,
        MouseButton.Auxiliary => 4,
        MouseButton.Secondary => 2,
        _ => 1,
    };

    private static void ValidatePoint(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "Coordinates must be finite.");
        }
    }

    private readonly record struct KeyInput(string Key, bool Shift, bool Ctrl, bool Alt, bool Meta)
    {
        public KeyboardEvent Create(string type) => new(type, new EventInit(Bubbles: true, Cancelable: true))
        {
            Key = Key,
            ShiftKey = Shift,
            CtrlKey = Ctrl,
            AltKey = Alt,
            MetaKey = Meta,
        };
    }

    private readonly record struct PointerInput(
        double X,
        double Y,
        MouseButton Button,
        bool Shift,
        bool Ctrl,
        bool Alt,
        bool Meta)
    {
        private EventModifiers Modifiers =>
            (Shift ? EventModifiers.Shift : 0) |
            (Ctrl ? EventModifiers.Control : 0) |
            (Alt ? EventModifiers.Alt : 0) |
            (Meta ? EventModifiers.Meta : 0);

        public MouseEvent Mouse(string type, short button, int buttons, EventInit init, EventTarget? related) => new(type, init)
        {
            ClientX = X,
            ClientY = Y,
            Button = button,
            Buttons = (ushort)buttons,
            Modifiers = Modifiers,
            RelatedTarget = related,
        };

        public PointerEvent Pointer(
            string type,
            short button,
            int buttons,
            EventInit init,
            EventTarget? related,
            IReadOnlyList<PointerEvent>? coalesced = null) => new(type, init)
            {
                ClientX = X,
                ClientY = Y,
                Button = button,
                Buttons = (ushort)buttons,
                Modifiers = Modifiers,
                RelatedTarget = related,
                PointerId = PointerEvent.MousePointerId,
                PointerType = "mouse",
                IsPrimary = true,
                Pressure = buttons == 0 ? 0 : 0.5f,
                CoalescedEvents = coalesced ?? [],
            };
    }
}
