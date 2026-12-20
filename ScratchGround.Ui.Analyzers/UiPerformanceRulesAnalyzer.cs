using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace ScratchGround.Ui.Analyzers;

/// <summary>
/// Flags ScratchGround.Ui patterns that defeat frame buffer reuse, lose retained UI state across frames, or cause
/// avoidable per-frame heap allocations: calling single-subtree transforms in a loop, creating or completing a
/// <c>UiBuilder</c> inside a host <c>Describe</c> override, instantiating stateful UI models inside frame methods,
/// and boxing <c>UiBuilder.ElementScope</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UiPerformanceRulesAnalyzer : DiagnosticAnalyzer
{
    public const string SubtreeTransformInLoopId = "SGUI008";
    public const string HostDescribeBuilderUsageId = "SGUI009";
    public const string StatefulObjectInFrameMethodId = "SGUI010";
    public const string BoxedElementScopeId = "SGUI011";

    private const string UsageCategory = "ScratchGround.Ui.Usage";
    private const string PerformanceCategory = "ScratchGround.Ui.Performance";

    public static readonly DiagnosticDescriptor SubtreeTransformInLoopRule = new(
        id: SubtreeTransformInLoopId,
        title: "Batch subtree transforms outside loops",
        messageFormat: "Calling ElementPresentation.{0} inside a loop clones the frame on every iteration. Collect transforms with FramePresentation or ElementPresentation.Apply and apply them in one pass.",
        category: PerformanceCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "ElementPresentation.TranslateSubtree and MapSubtreeToBounds each allocate a full copy of the frame's elements and commands. Calling them in a loop multiplies per-frame allocations by the number of animated items.");

    public static readonly DiagnosticDescriptor HostDescribeBuilderUsageRule = new(
        id: HostDescribeBuilderUsageId,
        title: "Use the host-supplied UiBuilder in Describe",
        messageFormat: "Do not {0} inside {1}.Describe. Write elements into the host-provided UiBuilder parameter so the host can reuse its backing buffers.",
        category: UsageCategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "WindowsUiWindow.Describe and BrowserUiCanvas.Describe receive a host-owned UiBuilder whose backing storage is reused across frames. Allocating a new UiBuilder wastes memory every frame, and calling Complete on the host-owned builder throws InvalidOperationException.");

    public static readonly DiagnosticDescriptor StatefulObjectInFrameMethodRule = new(
        id: StatefulObjectInFrameMethodId,
        title: "Retain stateful UI objects across frames",
        messageFormat: "Creating {0} inside {1} discards its state and allocates every frame. Store it in a field on the window or scene and reuse it across frames.",
        category: UsageCategory,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Layout adapters, text editors, scroll models, transitions, and caret blink models retain state or native/managed scratch buffers across frames. Creating them unconditionally during Describe or PresentFrame resets state and causes per-frame allocations.");

    public static readonly DiagnosticDescriptor BoxedElementScopeRule = new(
        id: BoxedElementScopeId,
        title: "Avoid boxing UiBuilder.ElementScope",
        messageFormat: "Converting UiBuilder.ElementScope to {0} boxes the struct on the heap. Keep the concrete UiBuilder.ElementScope type (for example with 'using (ui.OpenElement(...))' or 'using var').",
        category: PerformanceCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "UiBuilder.ElementScope is a value type so 'using (ui.OpenElement(...))' allocates nothing. Assigning or returning it as IDisposable or object boxes it on the heap for every element.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            SubtreeTransformInLoopRule,
            HostDescribeBuilderUsageRule,
            StatefulObjectInFrameMethodRule,
            BoxedElementScopeRule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            Compilation compilation = start.Compilation;
            INamedTypeSymbol? uiBuilder = compilation.GetTypeByMetadataName("ScratchGround.UiBuilder");
            if (uiBuilder is null)
            {
                return;
            }

            var types = new Types(
                uiBuilder,
                compilation.GetTypeByMetadataName("ScratchGround.UiBuilder+ElementScope"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementPresentation"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementFrame"),
                compilation.GetTypeByMetadataName("ScratchGround.ITextLayoutMeasurer"),
                compilation.GetTypeByMetadataName("ScratchGround.WindowsUiWindow"),
                compilation.GetTypeByMetadataName("ScratchGround.BrowserUiCanvas"),
                BuildStatefulTypes(compilation));

            start.RegisterOperationAction(c => AnalyzeInvocation(c, types), OperationKind.Invocation);
            start.RegisterOperationAction(c => AnalyzeObjectCreation(c, types), OperationKind.ObjectCreation);
            start.RegisterOperationAction(c => AnalyzeConversion(c, types), OperationKind.Conversion);
        });
    }

    private static ImmutableArray<INamedTypeSymbol> BuildStatefulTypes(Compilation compilation)
    {
        string[] names =
        [
            "ScratchGround.ClayLayoutAdapter",
            "ScratchGround.TextEditor",
            "ScratchGround.ScrollModel",
            "ScratchGround.ScrollArea",
            "ScratchGround.BoundsTransition",
            "ScratchGround.ScalarTransition",
            "ScratchGround.CaretBlinkModel"
        ];

        var builder = ImmutableArray.CreateBuilder<INamedTypeSymbol>(names.Length);
        foreach (string name in names)
        {
            if (compilation.GetTypeByMetadataName(name) is { } symbol)
            {
                builder.Add(symbol);
            }
        }

        return builder.ToImmutable();
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, Types types)
    {
        var invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;

        if (Is(method.ContainingType, types.ElementPresentation) &&
            (method.Name == "TranslateSubtree" || method.Name == "MapSubtreeToBounds") &&
            IsInsideLoop(invocation))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                SubtreeTransformInLoopRule,
                invocation.Syntax.GetLocation(),
                method.Name));
            return;
        }

        if (method.Name == "Complete" &&
            Is(method.ContainingType, types.UiBuilder) &&
            context.ContainingSymbol is IMethodSymbol enclosing &&
            IsHostDescribeOverride(enclosing, types))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                HostDescribeBuilderUsageRule,
                invocation.Syntax.GetLocation(),
                "call UiBuilder.Complete()",
                enclosing.ContainingType.Name));
        }
    }

    private static void AnalyzeObjectCreation(OperationAnalysisContext context, Types types)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (creation.Type is not INamedTypeSymbol createdType ||
            context.ContainingSymbol is not IMethodSymbol enclosing)
        {
            return;
        }

        if (Is(createdType, types.UiBuilder) && IsHostDescribeOverride(enclosing, types))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                HostDescribeBuilderUsageRule,
                creation.Syntax.GetLocation(),
                "allocate a new UiBuilder",
                enclosing.ContainingType.Name));
            return;
        }

        if (IsStatefulType(createdType, types) &&
            IsFrameMethod(enclosing, types) &&
            !IsLazyCacheInitialization(creation))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                StatefulObjectInFrameMethodRule,
                creation.Syntax.GetLocation(),
                createdType.Name,
                $"{enclosing.ContainingType.Name}.{enclosing.Name}"));
        }
    }

    private static void AnalyzeConversion(OperationAnalysisContext context, Types types)
    {
        if (types.ElementScope is null)
        {
            return;
        }

        var conversion = (IConversionOperation)context.Operation;
        if (conversion.Conversion.IsUserDefined ||
            !Is(conversion.Operand.Type, types.ElementScope) ||
            conversion.Type is null ||
            !conversion.Type.IsReferenceType)
        {
            return;
        }

        string targetName = conversion.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        context.ReportDiagnostic(Diagnostic.Create(
            BoxedElementScopeRule,
            conversion.Syntax.GetLocation(),
            targetName));
    }

    private static bool IsInsideLoop(IOperation operation)
    {
        for (IOperation? current = operation.Parent; current is not null; current = current.Parent)
        {
            if (current is ILoopOperation)
            {
                return true;
            }

            if (current is IAnonymousFunctionOperation or ILocalFunctionOperation or IMethodBodyOperation)
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsHostDescribeOverride(IMethodSymbol method, Types types)
    {
        if (method.Name != "Describe" || !method.IsOverride || !DerivesFromHostView(method.ContainingType, types))
        {
            return false;
        }

        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (Is(parameter.Type, types.UiBuilder))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFrameMethod(IMethodSymbol method, Types types)
    {
        if (method.Name == "Describe")
        {
            if (method.IsOverride && DerivesFromHostView(method.ContainingType, types))
            {
                return true;
            }

            foreach (IParameterSymbol parameter in method.Parameters)
            {
                if (Is(parameter.Type, types.UiBuilder) || Is(parameter.Type, types.TextLayoutMeasurer))
                {
                    return true;
                }
            }

            return false;
        }

        if (method.Name == "PresentFrame")
        {
            if (method.IsOverride && DerivesFromHostView(method.ContainingType, types))
            {
                return true;
            }

            foreach (IParameterSymbol parameter in method.Parameters)
            {
                if (Is(parameter.Type, types.ElementFrame))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool DerivesFromHostView(INamedTypeSymbol? type, Types types)
    {
        for (INamedTypeSymbol? current = type?.BaseType; current is not null; current = current.BaseType)
        {
            if (Is(current, types.WindowsUiWindow) || Is(current, types.BrowserUiCanvas))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsStatefulType(INamedTypeSymbol type, Types types)
    {
        foreach (INamedTypeSymbol candidate in types.StatefulTypes)
        {
            if (SymbolEqualityComparer.Default.Equals(type, candidate))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsLazyCacheInitialization(IObjectCreationOperation creation)
    {
        IOperation? parent = creation.Parent;
        while (parent is IConversionOperation)
        {
            parent = parent.Parent;
        }

        if (parent is ICoalesceAssignmentOperation or ICoalesceOperation)
        {
            return true;
        }

        // Allow guarded lazy population into a field or field-backed collection (e.g. if (!map.TryGetValue(...)) map[k] = new ...).
        bool storedInMember = parent is ISimpleAssignmentOperation
            {
                Target: IFieldReferenceOperation or IPropertyReferenceOperation or IArrayElementReferenceOperation
            } ||
            parent is IArgumentOperation { Parent: IInvocationOperation { Instance: IFieldReferenceOperation or IPropertyReferenceOperation } };

        if (!storedInMember)
        {
            return false;
        }

        for (IOperation? current = parent!.Parent; current is not null; current = current.Parent)
        {
            if (current is IConditionalOperation)
            {
                return true;
            }

            if (current is IAnonymousFunctionOperation or ILocalFunctionOperation or IMethodBodyOperation)
            {
                return false;
            }
        }

        return false;
    }

    private static bool Is(ITypeSymbol? actual, INamedTypeSymbol? expected) =>
        expected is not null && actual is not null && SymbolEqualityComparer.Default.Equals(actual, expected);

    private sealed class Types(
        INamedTypeSymbol uiBuilder,
        INamedTypeSymbol? elementScope,
        INamedTypeSymbol? elementPresentation,
        INamedTypeSymbol? elementFrame,
        INamedTypeSymbol? textLayoutMeasurer,
        INamedTypeSymbol? windowsUiWindow,
        INamedTypeSymbol? browserUiCanvas,
        ImmutableArray<INamedTypeSymbol> statefulTypes)
    {
        public INamedTypeSymbol UiBuilder { get; } = uiBuilder;
        public INamedTypeSymbol? ElementScope { get; } = elementScope;
        public INamedTypeSymbol? ElementPresentation { get; } = elementPresentation;
        public INamedTypeSymbol? ElementFrame { get; } = elementFrame;
        public INamedTypeSymbol? TextLayoutMeasurer { get; } = textLayoutMeasurer;
        public INamedTypeSymbol? WindowsUiWindow { get; } = windowsUiWindow;
        public INamedTypeSymbol? BrowserUiCanvas { get; } = browserUiCanvas;
        public ImmutableArray<INamedTypeSymbol> StatefulTypes { get; } = statefulTypes;
    }
}
