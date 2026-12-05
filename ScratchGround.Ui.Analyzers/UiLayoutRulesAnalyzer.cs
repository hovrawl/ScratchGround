using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace ScratchGround.Ui.Analyzers;

/// <summary>
/// Compile-time Roslyn analyzer enforcing <c>ScratchGround.ClayLayoutAdapter</c> layout rules
/// on <c>UiBuilder.OpenElement</c> calls so invalid UI trees are flagged during build / in the IDE
/// instead of throwing at runtime.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UiLayoutRulesAnalyzer : DiagnosticAnalyzer
{
    public const string WrappedTextAncestorId = "SGUI001";
    public const string TextElementHasChildrenId = "SGUI002";
    public const string InteractiveElementIdentityId = "SGUI003";
    public const string DuplicateSiblingId = "SGUI004";
    public const string InvalidLayoutGeometryId = "SGUI005";

    private const string Category = "ScratchGround.Ui.Layout";

    public static readonly DiagnosticDescriptor WrappedTextAncestorRule = new(
        id: WrappedTextAncestorId,
        title: "Wrapped Fit/Grow text requires a Column ancestor chain with Fixed or Grow width",
        messageFormat: "Wrapped Fit/Grow text requires every ancestor to be a Column with Fixed or Grow width (broken by {0}); use ElementSize.Fixed(...) on this text element or keep all ancestors as Fixed/Grow Columns",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "ClayLayoutAdapter throws NotSupportedException when wrapped text with Fit or Grow width has any Row or Fit-width ancestor.",
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly DiagnosticDescriptor TextElementHasChildrenRule = new(
        id: TextElementHasChildrenId,
        title: "Text-bearing elements must be leaves",
        messageFormat: "Text-bearing element '{0}' must be a leaf and cannot contain child elements; use a child label inside a container",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "ClayLayoutAdapter throws NotSupportedException when an element with ElementOptions.Text contains child elements.");

    public static readonly DiagnosticDescriptor InteractiveElementIdentityRule = new(
        id: InteractiveElementIdentityId,
        title: "Interactive elements require a named local ID and non-empty action",
        messageFormat: "Interactive element requires a non-empty local ID and a non-empty action ({0})",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "ClayLayoutAdapter throws ArgumentException when an element with ElementInteraction has a null/empty ID or empty action.");

    public static readonly DiagnosticDescriptor DuplicateSiblingIdRule = new(
        id: DuplicateSiblingId,
        title: "Sibling element IDs must be unique",
        messageFormat: "Element ID '{0}' is duplicated among siblings in the same container",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "UiBuilder and ClayLayoutAdapter throw ArgumentException when two sibling elements share the same local ID.");

    public static readonly DiagnosticDescriptor InvalidLayoutGeometryRule = new(
        id: InvalidLayoutGeometryId,
        title: "Invalid layout spacing or wrapped fixed content width",
        messageFormat: "Invalid layout geometry: {0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "ClayLayoutAdapter requires non-negative integral Padding/Gap and positive wrapped Fixed content width (Width - 2 * Padding > 0).");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            WrappedTextAncestorRule,
            TextElementHasChildrenRule,
            InteractiveElementIdentityRule,
            DuplicateSiblingIdRule,
            InvalidLayoutGeometryRule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext startContext)
    {
        INamedTypeSymbol? uiBuilderType = startContext.Compilation.GetTypeByMetadataName("ScratchGround.UiBuilder");
        if (uiBuilderType is null)
        {
            return;
        }

        INamedTypeSymbol? elementOptionsType = startContext.Compilation.GetTypeByMetadataName("ScratchGround.ElementOptions");
        INamedTypeSymbol? elementLayoutType = startContext.Compilation.GetTypeByMetadataName("ScratchGround.ElementLayout");
        INamedTypeSymbol? elementSizeType = startContext.Compilation.GetTypeByMetadataName("ScratchGround.ElementSize");
        INamedTypeSymbol? elementTextType = startContext.Compilation.GetTypeByMetadataName("ScratchGround.ElementText");
        INamedTypeSymbol? elementInteractionType = startContext.Compilation.GetTypeByMetadataName("ScratchGround.ElementInteraction");

        if (elementOptionsType is null || elementLayoutType is null || elementSizeType is null ||
            elementTextType is null || elementInteractionType is null)
        {
            return;
        }

        var symbols = new UiSymbols(
            uiBuilderType,
            elementOptionsType,
            elementLayoutType,
            elementSizeType,
            elementTextType,
            elementInteractionType);

        var methodAnalyses = new ConcurrentDictionary<IMethodSymbol, MethodAnalysis>(SymbolEqualityComparer.Default);

        startContext.RegisterOperationBlockAction(blockContext =>
        {
            if (blockContext.OwningSymbol is not IMethodSymbol method)
            {
                return;
            }

            IMethodSymbol key = method.OriginalDefinition;
            MethodAnalysis analysis = methodAnalyses.GetOrAdd(key, static m => new MethodAnalysis(m));

            foreach (IOperation block in blockContext.OperationBlocks)
            {
                var walker = new LayoutOperationWalker(symbols, analysis, blockContext.ReportDiagnostic);
                walker.Visit(block);
            }
        });

        startContext.RegisterCompilationEndAction(endContext =>
        {
            if (methodAnalyses.IsEmpty)
            {
                return;
            }

            // Propagate broken column-width chains across helper calls (fixed-point BFS).
            // Example: DescribeWorkspace (Row) -> DescribeInspectorPanel (Column Fixed) -> DescribeProjectPanel (Wrapped Grow text).
            Dictionary<IMethodSymbol, string> brokenCallerReason = new(SymbolEqualityComparer.Default);
            Queue<IMethodSymbol> queue = new();

            foreach (MethodAnalysis m in methodAnalyses.Values)
            {
                foreach (HelperCall call in m.GetHelperCallsSnapshot())
                {
                    if (call.BrokenAncestorReason is not null &&
                        methodAnalyses.ContainsKey(call.Target) &&
                        !brokenCallerReason.ContainsKey(call.Target))
                    {
                        brokenCallerReason[call.Target] = call.BrokenAncestorReason;
                        queue.Enqueue(call.Target);
                    }
                }
            }

            while (queue.Count > 0)
            {
                IMethodSymbol current = queue.Dequeue();
                string reason = brokenCallerReason[current];
                if (!methodAnalyses.TryGetValue(current, out MethodAnalysis? currentAnalysis))
                {
                    continue;
                }

                foreach (HelperCall call in currentAnalysis.GetHelperCallsSnapshot())
                {
                    if (methodAnalyses.ContainsKey(call.Target) && !brokenCallerReason.ContainsKey(call.Target))
                    {
                        string propagatedReason = call.BrokenAncestorReason ?? reason;
                        brokenCallerReason[call.Target] = propagatedReason;
                        queue.Enqueue(call.Target);
                    }
                }
            }

            // Report cross-method SGUI001 violations for wrapped Fit/Grow text inside helper methods
            // whose callers placed them inside a Row or Fit-width ancestor.
            foreach (MethodAnalysis m in methodAnalyses.Values)
            {
                if (brokenCallerReason.TryGetValue(m.Method, out string? callerReason))
                {
                    foreach (WrappedTextSite site in m.GetDeferredWrappedTextSitesSnapshot())
                    {
                        endContext.ReportDiagnostic(Diagnostic.Create(
                            WrappedTextAncestorRule,
                            site.Location,
                            callerReason));
                    }
                }

                // Report SGUI001 for parameterized wrapped-text helpers (e.g., Label(..., wrap: true))
                // called inside a broken ancestor chain without a Fixed width guard.
                string? inheritedBroken = brokenCallerReason.TryGetValue(m.Method, out string? cr) ? cr : null;
                foreach (HelperCall call in m.GetHelperCallsSnapshot())
                {
                    if (!methodAnalyses.TryGetValue(call.Target, out MethodAnalysis? callee))
                    {
                        continue;
                    }

                    ParameterizedWrappedTextSite[] paramSites = callee.GetParameterizedWrappedTextSitesSnapshot();
                    if (paramSites.Length == 0)
                    {
                        continue;
                    }

                    foreach (ParameterizedWrappedTextSite site in paramSites)
                    {
                        if (!call.IsBoolParamTrue(site.WrapParamName))
                        {
                            continue;
                        }

                        if (site.FixedGuardParamName is not null && !call.IsParamKnownNull(site.FixedGuardParamName))
                        {
                            continue;
                        }

                        string? broken = site.LocalBrokenReason ?? call.BrokenAncestorReason ?? inheritedBroken;
                        if (broken is not null)
                        {
                            endContext.ReportDiagnostic(Diagnostic.Create(
                                WrappedTextAncestorRule,
                                call.Location,
                                broken));
                        }
                    }
                }
            }
        });
    }

    private sealed class LayoutOperationWalker(
        UiSymbols symbols,
        MethodAnalysis analysis,
        Action<Diagnostic> reportDiagnostic)
    {
        private readonly Stack<OpenScopeInfo> scopeStack = new();

        public void Visit(IOperation? operation)
        {
            if (operation is null)
            {
                return;
            }

            // Track duplicate sibling IDs per lexical block.
            if (operation is IBlockOperation block)
            {
                VisitBlock(block);
                return;
            }

            // Handle `using (ui.OpenElement(...)) { ... }`
            if (operation is IUsingOperation usingOp)
            {
                IInvocationOperation? openCall = FindOpenElementInvocation(usingOp.Resources);
                if (openCall is not null)
                {
                    OpenScopeInfo scope = InspectOpenElement(openCall, hasImplicitDisposalScope: true);
                    scopeStack.Push(scope);
                    Visit(usingOp.Body);
                    scopeStack.Pop();
                    return;
                }
            }

            // Handle `using var _ = ui.OpenElement(...);` inside a block (handled in VisitBlock so scope lasts until block end).
            if (operation is IInvocationOperation invocation)
            {
                if (IsOpenElement(invocation, symbols))
                {
                    // Standalone OpenElement (not wrapped in IUsingOperation directly, e.g. assigned or returned)
                    InspectOpenElement(invocation, hasImplicitDisposalScope: false);
                }
                else if (invocation.TargetMethod.ContainingAssembly is not null &&
                         SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingAssembly, analysis.Method.ContainingAssembly))
                {
                    // Record helper method call (even across types/static widget classes in the same compilation!)
                    // along with whether the current ancestor chain is broken and constant bool/null arguments.
                    string? broken = GetBrokenAncestorReason();
                    analysis.AddHelperCall(CreateHelperCall(invocation, broken));
                }
            }

            foreach (IOperation child in operation.ChildOperations)
            {
                Visit(child);
            }
        }

        private void VisitBlock(IBlockOperation block)
        {
            int pushedCount = 0;
            HashSet<string> seenSiblingIds = new(StringComparer.Ordinal);

            foreach (IOperation stmt in block.Operations)
            {
                // Check for `using var x = ui.OpenElement(...);`
                if (stmt is IUsingDeclarationOperation usingDecl)
                {
                    IInvocationOperation? openCall = FindOpenElementInvocation(usingDecl.DeclarationGroup);
                    if (openCall is not null)
                    {
                        OpenScopeInfo scope = InspectOpenElement(openCall, hasImplicitDisposalScope: true);
                        CheckSiblingDuplicate(openCall, scope.ElementId, seenSiblingIds);
                        scopeStack.Push(scope);
                        pushedCount++;
                        continue;
                    }
                }

                // Check for direct sibling `using (ui.OpenElement("id", ...))` in this block.
                if (stmt is IUsingOperation usingOp)
                {
                    IInvocationOperation? openCall = FindOpenElementInvocation(usingOp.Resources);
                    if (openCall is not null)
                    {
                        OpenScopeInfo scope = InspectOpenElement(openCall, hasImplicitDisposalScope: true);
                        CheckSiblingDuplicate(openCall, scope.ElementId, seenSiblingIds);
                        scopeStack.Push(scope);
                        Visit(usingOp.Body);
                        scopeStack.Pop();
                        continue;
                    }
                }

                Visit(stmt);
            }

            while (pushedCount-- > 0)
            {
                scopeStack.Pop();
            }
        }

        private void CheckSiblingDuplicate(IInvocationOperation openCall, string? elementId, HashSet<string> seenSiblingIds)
        {
            if (string.IsNullOrEmpty(elementId))
            {
                return;
            }

            if (!seenSiblingIds.Add(elementId!))
            {
                reportDiagnostic(Diagnostic.Create(
                    DuplicateSiblingIdRule,
                    openCall.Syntax.GetLocation(),
                    elementId));
            }
        }

        private OpenScopeInfo InspectOpenElement(IInvocationOperation openCall, bool hasImplicitDisposalScope)
        {
            // SGUI002: If any direct parent scope has Text, it is not a leaf!
            if (scopeStack.Count > 0)
            {
                OpenScopeInfo parent = scopeStack.Peek();
                if (parent.HasText && !parent.ReportedNonLeaf)
                {
                    parent.ReportedNonLeaf = true;
                    reportDiagnostic(Diagnostic.Create(
                        TextElementHasChildrenRule,
                        parent.Location,
                        parent.ElementId ?? "(anonymous)"));
                }
            }

            string? elementId = null;
            bool elementIdIsKnownNullOrWhitespace = false;
            IOperation? optionsArg = null;

            foreach (IArgumentOperation arg in openCall.Arguments)
            {
                if (arg.Parameter is null)
                {
                    continue;
                }

                if (arg.Parameter.Name == "id")
                {
                    if (arg.IsImplicit)
                    {
                        elementIdIsKnownNullOrWhitespace = true;
                    }
                    else if (arg.Value.ConstantValue.HasValue)
                    {
                        if (arg.Value.ConstantValue.Value is string s)
                        {
                            elementId = s;
                            if (string.IsNullOrWhiteSpace(s))
                            {
                                elementIdIsKnownNullOrWhitespace = true;
                            }
                        }
                        else if (arg.Value.ConstantValue.Value is null)
                        {
                            elementIdIsKnownNullOrWhitespace = true;
                        }
                    }
                }
                else if (arg.Parameter.Name == "options")
                {
                    optionsArg = UnwrapConversion(arg.Value);
                }
            }

            ParsedOptions parsed = ParseElementOptions(optionsArg, symbols);

            // SGUI003: Interactive elements require a named local ID and non-empty action.
            if (parsed.HasInteraction)
            {
                if (elementIdIsKnownNullOrWhitespace)
                {
                    reportDiagnostic(Diagnostic.Create(
                        InteractiveElementIdentityRule,
                        openCall.Syntax.GetLocation(),
                        "missing or empty element ID"));
                }
                else if (parsed.InteractionActionIsKnownEmpty)
                {
                    reportDiagnostic(Diagnostic.Create(
                        InteractiveElementIdentityRule,
                        parsed.InteractionLocation ?? openCall.Syntax.GetLocation(),
                        "empty action string"));
                }
            }

            // SGUI005: Negative / fractional Padding or Gap, or Fixed wrapped text with non-positive content width.
            if (parsed.Padding is { } pad)
            {
                if (pad < 0 || pad != Math.Truncate(pad) || pad > ushort.MaxValue)
                {
                    reportDiagnostic(Diagnostic.Create(
                        InvalidLayoutGeometryRule,
                        parsed.LayoutLocation ?? openCall.Syntax.GetLocation(),
                        $"Padding ({pad}) must be a non-negative whole number"));
                }
            }

            if (parsed.Gap is { } gap)
            {
                if (gap < 0 || gap != Math.Truncate(gap) || gap > ushort.MaxValue)
                {
                    reportDiagnostic(Diagnostic.Create(
                        InvalidLayoutGeometryRule,
                        parsed.LayoutLocation ?? openCall.Syntax.GetLocation(),
                        $"Gap ({gap}) must be a non-negative whole number"));
                }
            }

            // SGUI001 & SGUI005 for wrapped text.
            if (parsed.HasText && parsed.TextWrap == true)
            {
                if (parsed.WidthMode == SizeModeKind.Fixed)
                {
                    if (parsed.FixedWidthValue is { } fw)
                    {
                        float p = parsed.Padding ?? 0f;
                        if (fw - 2f * p <= 0f)
                        {
                            reportDiagnostic(Diagnostic.Create(
                                InvalidLayoutGeometryRule,
                                parsed.TextLocation ?? openCall.Syntax.GetLocation(),
                                $"Fixed wrapped text content width ({fw} - 2 * {p} = {fw - 2f * p}) must be positive"));
                        }
                    }
                }
                else if (parsed.WidthMode is SizeModeKind.Fit or SizeModeKind.Grow or SizeModeKind.FitOrGrow &&
                         parsed.FixedGuardParamName is null &&
                         parsed.FixedWhenBoolParamTrue is null)
                {
                    Location reportLoc = parsed.TextLocation ?? openCall.Syntax.GetLocation();
                    string? broken = GetBrokenAncestorReason();
                    if (broken is not null)
                    {
                        reportDiagnostic(Diagnostic.Create(
                            WrappedTextAncestorRule,
                            reportLoc,
                            broken));
                    }
                    else
                    {
                        // Still record as deferred in case a caller invokes this method inside a Row / Fit ancestor!
                        analysis.AddDeferredWrappedTextSite(new WrappedTextSite(reportLoc));
                    }
                }
            }
            else if (parsed.HasText &&
                     parsed.TextWrapParamName is { } wrapParam &&
                     parsed.WidthMode is SizeModeKind.Fit or SizeModeKind.Grow or SizeModeKind.FitOrGrow &&
                     !string.Equals(parsed.FixedWhenBoolParamTrue, wrapParam, StringComparison.Ordinal))
            {
                Location reportLoc = parsed.TextLocation ?? openCall.Syntax.GetLocation();
                analysis.AddParameterizedWrappedTextSite(new ParameterizedWrappedTextSite(
                    reportLoc,
                    wrapParam,
                    parsed.FixedGuardParamName,
                    GetBrokenAncestorReason()));
            }

            // Determine whether THIS element breaks the column-width chain for its descendants.
            string? breaksChainReason = null;
            if (parsed.Direction == DirectionKind.Row)
            {
                breaksChainReason = elementId is not null ? $"Row ancestor '{elementId}'" : "a Row ancestor";
            }
            else if (parsed.WidthMode == SizeModeKind.Fit)
            {
                breaksChainReason = elementId is not null ? $"Fit-width ancestor '{elementId}'" : "a Fit-width ancestor";
            }

            return new OpenScopeInfo(
                elementId,
                openCall.Syntax.GetLocation(),
                parsed.HasText,
                breaksChainReason);
        }

        private string? GetBrokenAncestorReason()
        {
            foreach (OpenScopeInfo scope in scopeStack)
            {
                if (scope.BreaksChainReason is not null)
                {
                    return scope.BreaksChainReason;
                }
            }

            return null;
        }

        private IInvocationOperation? FindOpenElementInvocation(IOperation? op)
        {
            if (op is null)
            {
                return null;
            }

            op = UnwrapConversion(op);
            if (op is IInvocationOperation inv && IsOpenElement(inv, symbols))
            {
                return inv;
            }

            if (op is IVariableDeclarationGroupOperation group)
            {
                foreach (IVariableDeclarationOperation decl in group.Declarations)
                {
                    foreach (IVariableDeclaratorOperation declarator in decl.Declarators)
                    {
                        IInvocationOperation? found = FindOpenElementInvocation(declarator.Initializer?.Value);
                        if (found is not null)
                        {
                            return found;
                        }
                    }

                    IInvocationOperation? groupFound = FindOpenElementInvocation(decl.Initializer?.Value);
                    if (groupFound is not null)
                    {
                        return groupFound;
                    }
                }
            }

            return null;
        }
    }

    private static bool IsOpenElement(IInvocationOperation inv, UiSymbols symbols) =>
        inv.TargetMethod.Name == "OpenElement" &&
        SymbolEqualityComparer.Default.Equals(inv.TargetMethod.ContainingType, symbols.UiBuilder);

    private static IOperation? UnwrapConversion(IOperation? op)
    {
        while (op is IConversionOperation conv)
        {
            op = conv.Operand;
        }

        return op;
    }

    private static ParsedOptions ParseElementOptions(IOperation? optionsOp, UiSymbols symbols)
    {
        var result = new ParsedOptions();
        if (optionsOp is null)
        {
            // Default ElementOptions: Column, Width = Fit, Height = Fit, Padding = 0, Gap = 0, no Text/Interaction.
            return result;
        }

        if (optionsOp is not IObjectCreationOperation creation ||
            !SymbolEqualityComparer.Default.Equals(creation.Type, symbols.ElementOptions))
        {
            // Dynamic/variable ElementOptions — don't guess.
            result.WidthMode = SizeModeKind.Unknown;
            result.Direction = DirectionKind.Unknown;
            return result;
        }

        if (creation.Initializer is null)
        {
            return result;
        }

        foreach (IOperation init in creation.Initializer.Initializers)
        {
            if (init is not ISimpleAssignmentOperation assign ||
                assign.Target is not IPropertyReferenceOperation propRef)
            {
                continue;
            }

            string propName = propRef.Property.Name;
            IOperation? value = UnwrapConversion(assign.Value);

            if (propName == "Layout")
            {
                ParseLayout(value, symbols, result);
            }
            else if (propName == "Text")
            {
                ParseText(value, symbols, result);
            }
            else if (propName == "Interaction")
            {
                ParseInteraction(value, symbols, result);
            }
        }

        return result;
    }

    private static void ParseLayout(IOperation? layoutOp, UiSymbols symbols, ParsedOptions result)
    {
        if (layoutOp is null)
        {
            return;
        }

        if (layoutOp is not IObjectCreationOperation creation ||
            !SymbolEqualityComparer.Default.Equals(creation.Type, symbols.ElementLayout))
        {
            result.Direction = DirectionKind.Unknown;
            result.WidthMode = SizeModeKind.Unknown;
            return;
        }

        result.LayoutLocation = creation.Syntax.GetLocation();

        foreach (IArgumentOperation arg in creation.Arguments)
        {
            if (arg.Parameter is null)
            {
                continue;
            }

            switch (arg.Parameter.Name)
            {
                case "Direction":
                    if (arg.Value.ConstantValue.HasValue && arg.Value.ConstantValue.Value is int dirVal)
                    {
                        result.Direction = dirVal == 1 ? DirectionKind.Row : DirectionKind.Column;
                    }
                    else if (!arg.IsImplicit)
                    {
                        result.Direction = DirectionKind.Unknown;
                    }
                    break;
                case "Padding":
                    if (TryGetFloatConstant(arg.Value, out float p))
                    {
                        result.Padding = p;
                    }
                    break;
                case "Gap":
                    if (TryGetFloatConstant(arg.Value, out float g))
                    {
                        result.Gap = g;
                    }
                    break;
            }
        }

        if (creation.Initializer is not null)
        {
            foreach (IOperation init in creation.Initializer.Initializers)
            {
                if (init is not ISimpleAssignmentOperation assign ||
                    assign.Target is not IPropertyReferenceOperation propRef)
                {
                    continue;
                }

                IOperation? val = UnwrapConversion(assign.Value);
                switch (propRef.Property.Name)
                {
                    case "Direction":
                        if (val?.ConstantValue.HasValue == true && val.ConstantValue.Value is int d)
                        {
                            result.Direction = d == 1 ? DirectionKind.Row : DirectionKind.Column;
                        }
                        else
                        {
                            result.Direction = DirectionKind.Unknown;
                        }
                        break;
                    case "Padding":
                        if (val is not null && TryGetFloatConstant(val, out float p))
                        {
                            result.Padding = p;
                        }
                        break;
                    case "Gap":
                        if (val is not null && TryGetFloatConstant(val, out float g))
                        {
                            result.Gap = g;
                        }
                        break;
                    case "Width":
                        ParseElementSize(val, symbols, out SizeModeKind mode, out float? fixedVal,
                            out string? fixedGuardParam, out string? fixedWhenBoolParamTrue);
                        result.WidthMode = mode;
                        result.FixedWidthValue = fixedVal;
                        result.FixedGuardParamName = fixedGuardParam;
                        result.FixedWhenBoolParamTrue = fixedWhenBoolParamTrue;
                        break;
                }
            }
        }
    }

    private static void ParseElementSize(
        IOperation? sizeOp,
        UiSymbols symbols,
        out SizeModeKind mode,
        out float? fixedValue,
        out string? fixedGuardParam,
        out string? fixedWhenBoolParamTrue)
    {
        mode = SizeModeKind.Unknown;
        fixedValue = null;
        fixedGuardParam = null;
        fixedWhenBoolParamTrue = null;

        if (sizeOp is null)
        {
            return;
        }

        if (sizeOp is IConditionalOperation cond)
        {
            ParseElementSize(UnwrapConversion(cond.WhenTrue), symbols, out SizeModeKind trueMode, out _,
                out string? trueGuard, out string? trueBoolGuard);
            ParseElementSize(UnwrapConversion(cond.WhenFalse), symbols, out SizeModeKind falseMode, out _,
                out string? falseGuard, out string? falseBoolGuard);

            bool trueIsNonFixed = trueMode is SizeModeKind.Fit or SizeModeKind.Grow or SizeModeKind.FitOrGrow;
            bool falseIsNonFixed = falseMode is SizeModeKind.Fit or SizeModeKind.Grow or SizeModeKind.FitOrGrow;

            if (trueMode == SizeModeKind.Fit && falseMode == SizeModeKind.Fit)
            {
                mode = SizeModeKind.Fit;
            }
            else if (trueMode == SizeModeKind.Grow && falseMode == SizeModeKind.Grow)
            {
                mode = SizeModeKind.Grow;
            }
            else if (trueMode == SizeModeKind.Fixed && falseMode == SizeModeKind.Fixed)
            {
                mode = SizeModeKind.Fixed;
            }
            else if (trueIsNonFixed && falseIsNonFixed)
            {
                mode = SizeModeKind.FitOrGrow;
            }
            else if (trueMode == SizeModeKind.Fixed && falseIsNonFixed)
            {
                mode = SizeModeKind.FitOrGrow;
                fixedWhenBoolParamTrue = falseBoolGuard;
                fixedGuardParam = falseGuard;
                if (TryGetNullGuardParameter(cond.Condition, out string? guardParam))
                {
                    fixedGuardParam = guardParam;
                }
                else if (UnwrapConversion(cond.Condition) is IParameterReferenceOperation boolParamRef)
                {
                    fixedWhenBoolParamTrue = boolParamRef.Parameter.Name;
                }
            }
            else if (falseMode == SizeModeKind.Fixed && trueIsNonFixed)
            {
                mode = SizeModeKind.FitOrGrow;
                fixedGuardParam = trueGuard;
                fixedWhenBoolParamTrue = trueBoolGuard;
            }

            return;
        }

        if (sizeOp is IPropertyReferenceOperation propRef &&
            SymbolEqualityComparer.Default.Equals(propRef.Property.ContainingType, symbols.ElementSize))
        {
            if (propRef.Property.Name == "Fit")
            {
                mode = SizeModeKind.Fit;
            }
            else if (propRef.Property.Name == "Grow")
            {
                mode = SizeModeKind.Grow;
            }

            return;
        }

        if (sizeOp is IInvocationOperation inv &&
            inv.TargetMethod.Name == "Fixed" &&
            SymbolEqualityComparer.Default.Equals(inv.TargetMethod.ContainingType, symbols.ElementSize))
        {
            mode = SizeModeKind.Fixed;
            if (inv.Arguments.Length == 1 && TryGetFloatConstant(inv.Arguments[0].Value, out float fv))
            {
                fixedValue = fv;
            }

            return;
        }

        if (sizeOp is IObjectCreationOperation creation &&
            SymbolEqualityComparer.Default.Equals(creation.Type, symbols.ElementSize))
        {
            foreach (IArgumentOperation arg in creation.Arguments)
            {
                if (arg.Parameter?.Name == "Mode" && arg.Value.ConstantValue.HasValue && arg.Value.ConstantValue.Value is int m)
                {
                    mode = m switch
                    {
                        0 => SizeModeKind.Fit,
                        1 => SizeModeKind.Grow,
                        2 => SizeModeKind.Fixed,
                        _ => SizeModeKind.Unknown
                    };
                }
                else if (arg.Parameter?.Name == "Value" && TryGetFloatConstant(arg.Value, out float fv))
                {
                    fixedValue = fv;
                }
            }
        }
    }

    private static void ParseText(IOperation? textOp, UiSymbols symbols, ParsedOptions result)
    {
        if (textOp is null)
        {
            return;
        }

        if (textOp.ConstantValue.HasValue && textOp.ConstantValue.Value is null)
        {
            return;
        }

        // Only treat definitely non-null expressions (object creation) as HasText to avoid false positives on `cond ? new ElementText(...) : null`.
        if (textOp is not IObjectCreationOperation creation ||
            !SymbolEqualityComparer.Default.Equals(creation.Type, symbols.ElementText))
        {
            return;
        }

        result.HasText = true;
        result.TextLocation = creation.Syntax.GetLocation();

        foreach (IArgumentOperation arg in creation.Arguments)
        {
            if (arg.Parameter?.Name == "Wrap")
            {
                if (arg.Value.ConstantValue.HasValue && arg.Value.ConstantValue.Value is bool wrap)
                {
                    result.TextWrap = wrap;
                }
                else if (UnwrapConversion(arg.Value) is IParameterReferenceOperation paramRef)
                {
                    result.TextWrapParamName = paramRef.Parameter.Name;
                }
            }
        }

        if (creation.Initializer is not null)
        {
            foreach (IOperation init in creation.Initializer.Initializers)
            {
                if (init is ISimpleAssignmentOperation assign &&
                    assign.Target is IPropertyReferenceOperation propRef &&
                    propRef.Property.Name == "Wrap")
                {
                    if (assign.Value.ConstantValue.HasValue && assign.Value.ConstantValue.Value is bool wrap)
                    {
                        result.TextWrap = wrap;
                    }
                    else if (UnwrapConversion(assign.Value) is IParameterReferenceOperation paramRef)
                    {
                        result.TextWrapParamName = paramRef.Parameter.Name;
                    }
                }
            }
        }
    }

    private static void ParseInteraction(IOperation? interactionOp, UiSymbols symbols, ParsedOptions result)
    {
        if (interactionOp is null)
        {
            return;
        }

        if (interactionOp.ConstantValue.HasValue && interactionOp.ConstantValue.Value is null)
        {
            return;
        }

        if (interactionOp is not IObjectCreationOperation creation ||
            !SymbolEqualityComparer.Default.Equals(creation.Type, symbols.ElementInteraction))
        {
            return;
        }

        result.HasInteraction = true;
        result.InteractionLocation = creation.Syntax.GetLocation();

        foreach (IArgumentOperation arg in creation.Arguments)
        {
            if (arg.Parameter?.Name == "Action" && arg.Value.ConstantValue.HasValue)
            {
                if (arg.Value.ConstantValue.Value is null ||
                    (arg.Value.ConstantValue.Value is string s && string.IsNullOrWhiteSpace(s)))
                {
                    result.InteractionActionIsKnownEmpty = true;
                }
            }
        }
    }

    private static bool TryGetFloatConstant(IOperation op, out float value)
    {
        op = UnwrapConversion(op) ?? op;
        if (op.ConstantValue.HasValue && op.ConstantValue.Value is not null)
        {
            switch (op.ConstantValue.Value)
            {
                case float f:
                    value = f;
                    return true;
                case double d:
                    value = (float)d;
                    return true;
                case int i:
                    value = i;
                    return true;
                case long l:
                    value = l;
                    return true;
            }
        }

        value = 0f;
        return false;
    }

    private static HelperCall CreateHelperCall(IInvocationOperation invocation, string? brokenAncestorReason)
    {
        List<string>? trueBoolParams = null;
        List<string>? nullParams = null;

        foreach (IArgumentOperation arg in invocation.Arguments)
        {
            if (arg.Parameter is null)
            {
                continue;
            }

            if (arg.Value.ConstantValue.HasValue)
            {
                if (arg.Value.ConstantValue.Value is true)
                {
                    (trueBoolParams ??= []).Add(arg.Parameter.Name);
                }
                else if (arg.Value.ConstantValue.Value is null)
                {
                    (nullParams ??= []).Add(arg.Parameter.Name);
                }
            }
            else if (arg.IsImplicit && arg.Parameter.HasExplicitDefaultValue)
            {
                if (arg.Parameter.ExplicitDefaultValue is true)
                {
                    (trueBoolParams ??= []).Add(arg.Parameter.Name);
                }
                else if (arg.Parameter.ExplicitDefaultValue is null)
                {
                    (nullParams ??= []).Add(arg.Parameter.Name);
                }
            }
        }

        return new HelperCall(
            invocation.TargetMethod.OriginalDefinition,
            brokenAncestorReason,
            invocation.Syntax.GetLocation(),
            trueBoolParams,
            nullParams);
    }

    private static bool TryGetNullGuardParameter(IOperation? condition, out string? paramName)
    {
        paramName = null;
        condition = UnwrapConversion(condition);
        if (condition is null)
        {
            return false;
        }

        // `fixedWidth is { } width` or `fixedWidth is float width`
        if (condition is IIsPatternOperation isPattern &&
            UnwrapConversion(isPattern.Value) is IParameterReferenceOperation patParam)
        {
            paramName = patParam.Parameter.Name;
            return true;
        }

        // `fixedWidth.HasValue`
        if (condition is IPropertyReferenceOperation propRef &&
            propRef.Property.Name == "HasValue" &&
            UnwrapConversion(propRef.Instance) is IParameterReferenceOperation hasValParam)
        {
            paramName = hasValParam.Parameter.Name;
            return true;
        }

        // `fixedWidth != null`
        if (condition is IBinaryOperation bin && bin.OperatorKind == BinaryOperatorKind.NotEquals)
        {
            if (UnwrapConversion(bin.LeftOperand) is IParameterReferenceOperation lp &&
                bin.RightOperand.ConstantValue.HasValue && bin.RightOperand.ConstantValue.Value is null)
            {
                paramName = lp.Parameter.Name;
                return true;
            }

            if (UnwrapConversion(bin.RightOperand) is IParameterReferenceOperation rp &&
                bin.LeftOperand.ConstantValue.HasValue && bin.LeftOperand.ConstantValue.Value is null)
            {
                paramName = rp.Parameter.Name;
                return true;
            }
        }

        return false;
    }

    private enum DirectionKind
    {
        Column,
        Row,
        Unknown
    }

    private enum SizeModeKind
    {
        Fit,
        Grow,
        FitOrGrow,
        Fixed,
        Unknown
    }

    private sealed class ParsedOptions
    {
        public DirectionKind Direction { get; set; } = DirectionKind.Column;
        public SizeModeKind WidthMode { get; set; } = SizeModeKind.Fit;
        public float? FixedWidthValue { get; set; }
        public string? FixedGuardParamName { get; set; }
        public string? FixedWhenBoolParamTrue { get; set; }
        public float? Padding { get; set; }
        public float? Gap { get; set; }
        public Location? LayoutLocation { get; set; }

        public bool HasText { get; set; }
        public bool? TextWrap { get; set; }
        public string? TextWrapParamName { get; set; }
        public Location? TextLocation { get; set; }

        public bool HasInteraction { get; set; }
        public bool InteractionActionIsKnownEmpty { get; set; }
        public Location? InteractionLocation { get; set; }
    }

    private sealed class OpenScopeInfo(string? elementId, Location location, bool hasText, string? breaksChainReason)
    {
        public string? ElementId { get; } = elementId;
        public Location Location { get; } = location;
        public bool HasText { get; } = hasText;
        public string? BreaksChainReason { get; } = breaksChainReason;
        public bool ReportedNonLeaf { get; set; }
    }

    private sealed class MethodAnalysis(IMethodSymbol method)
    {
        private readonly object gate = new();
        private readonly List<HelperCall> helperCalls = [];
        private readonly List<WrappedTextSite> deferredWrappedTextSites = [];
        private readonly List<ParameterizedWrappedTextSite> parameterizedWrappedTextSites = [];

        public IMethodSymbol Method { get; } = method;

        public void AddHelperCall(HelperCall call)
        {
            lock (gate)
            {
                helperCalls.Add(call);
            }
        }

        public void AddDeferredWrappedTextSite(WrappedTextSite site)
        {
            lock (gate)
            {
                deferredWrappedTextSites.Add(site);
            }
        }

        public void AddParameterizedWrappedTextSite(ParameterizedWrappedTextSite site)
        {
            lock (gate)
            {
                parameterizedWrappedTextSites.Add(site);
            }
        }

        public HelperCall[] GetHelperCallsSnapshot()
        {
            lock (gate)
            {
                return helperCalls.ToArray();
            }
        }

        public WrappedTextSite[] GetDeferredWrappedTextSitesSnapshot()
        {
            lock (gate)
            {
                return deferredWrappedTextSites.ToArray();
            }
        }

        public ParameterizedWrappedTextSite[] GetParameterizedWrappedTextSitesSnapshot()
        {
            lock (gate)
            {
                return parameterizedWrappedTextSites.ToArray();
            }
        }
    }

    private readonly struct HelperCall(
        IMethodSymbol target,
        string? brokenAncestorReason,
        Location location,
        List<string>? trueBoolParams,
        List<string>? nullParams)
    {
        public IMethodSymbol Target { get; } = target;
        public string? BrokenAncestorReason { get; } = brokenAncestorReason;
        public Location Location { get; } = location;

        public bool IsBoolParamTrue(string paramName) =>
            trueBoolParams is not null && trueBoolParams.Contains(paramName);

        public bool IsParamKnownNull(string paramName) =>
            nullParams is not null && nullParams.Contains(paramName);
    }

    private readonly struct WrappedTextSite(Location location)
    {
        public Location Location { get; } = location;
    }

    private readonly struct ParameterizedWrappedTextSite(
        Location location,
        string wrapParamName,
        string? fixedGuardParamName,
        string? localBrokenReason)
    {
        public Location Location { get; } = location;
        public string WrapParamName { get; } = wrapParamName;
        public string? FixedGuardParamName { get; } = fixedGuardParamName;
        public string? LocalBrokenReason { get; } = localBrokenReason;
    }

    private sealed class UiSymbols(
        INamedTypeSymbol uiBuilder,
        INamedTypeSymbol elementOptions,
        INamedTypeSymbol elementLayout,
        INamedTypeSymbol elementSize,
        INamedTypeSymbol elementText,
        INamedTypeSymbol elementInteraction)
    {
        public INamedTypeSymbol UiBuilder { get; } = uiBuilder;
        public INamedTypeSymbol ElementOptions { get; } = elementOptions;
        public INamedTypeSymbol ElementLayout { get; } = elementLayout;
        public INamedTypeSymbol ElementSize { get; } = elementSize;
        public INamedTypeSymbol ElementText { get; } = elementText;
        public INamedTypeSymbol ElementInteraction { get; } = elementInteraction;
    }
}
