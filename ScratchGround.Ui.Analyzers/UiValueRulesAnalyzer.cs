using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace ScratchGround.Ui.Analyzers;

/// <summary>
/// Flags ScratchGround.Ui calls that always fail at runtime and can be seen from the source alone: an element scope
/// that is opened but never closed, constant sizes, offsets, radii, text styles or run weights that layout, the text
/// service or <c>TextRuns.Create</c> reject, and layout options (size limits, percent, aspect ratio, padding sides)
/// out of range.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UiValueRulesAnalyzer : DiagnosticAnalyzer
{
    public const string ElementScopeNotClosedId = "SGUI006";
    public const string InvalidConstantValueId = "SGUI007";
    public const string InvalidLayoutOptionId = "SGUI012";

    private const string Category = "ScratchGround.Ui.Usage";

    public static readonly DiagnosticDescriptor ElementScopeNotClosedRule = new(
        id: ElementScopeNotClosedId,
        title: "Element scopes must be closed",
        messageFormat: "The scope returned by OpenElement{0} is never closed, so UiBuilder.Complete will throw. Open it in a using statement or a using declaration.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "UiBuilder.Complete throws InvalidOperationException while any element scope is still open, and a later sibling opened inside the unclosed scope becomes its child instead.");

    public static readonly DiagnosticDescriptor InvalidConstantValueRule = new(
        id: InvalidConstantValueId,
        title: "Constant value is rejected at runtime",
        messageFormat: "{0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Fixed sizes, border widths and radii, interaction radii must be finite and 0 or more; clip and floating offsets and element transform angles, factors, distances and origins must be finite; text styles need a family, a positive size and a weight from 1 through 999; text runs need a start of 0 or more, a length above 0 and a weight from 1 through 999. Otherwise layout, drawing or TextRuns.Create throws.");

    public static readonly DiagnosticDescriptor InvalidLayoutOptionRule = new(
        id: InvalidLayoutOptionId,
        title: "Layout option is out of range",
        messageFormat: "{0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "ElementSize Min and Max must be finite and 0 or more, with a Max other than 0 not below Min; a Percent size must be from 0 to 1; ElementLayout.AspectRatio must be finite and 0 or more; ElementPadding sides must be whole numbers from 0 to 65535. Otherwise layout throws ArgumentOutOfRangeException.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(ElementScopeNotClosedRule, InvalidConstantValueRule, InvalidLayoutOptionRule);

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
                compilation.GetTypeByMetadataName("ScratchGround.ElementSize"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementSizeMode"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementBorder"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementInteraction"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementClip"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementFloating"),
                compilation.GetTypeByMetadataName("ScratchGround.TextStyle"),
                compilation.GetTypeByMetadataName("ScratchGround.TextRun"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementLayout"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementPadding"),
                compilation.GetTypeByMetadataName("ScratchGround.ElementTransform"));

            start.RegisterOperationAction(c => AnalyzeInvocation(c, types), OperationKind.Invocation);
            start.RegisterOperationAction(c => AnalyzeCreation(c, types), OperationKind.ObjectCreation);
            start.RegisterOperationAction(c => AnalyzeWith(c, types), OperationKind.With);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, Types types)
    {
        var invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;

        if (method.Name == "OpenElement" && Is(method.ContainingType, types.UiBuilder))
        {
            IOperation? parent = invocation.Parent;
            while (parent is IConversionOperation)
            {
                parent = parent.Parent;
            }

            bool discarded = parent is IExpressionStatementOperation ||
                             (parent is ISimpleAssignmentOperation { Target: IDiscardOperation } assignment &&
                              assignment.Parent is IExpressionStatementOperation);
            if (discarded)
            {
                string id = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Name == "id") is { IsImplicit: false } idArg &&
                            idArg.Value.ConstantValue is { HasValue: true, Value: string name }
                    ? $"(\"{name}\")"
                    : "";
                context.ReportDiagnostic(Diagnostic.Create(ElementScopeNotClosedRule, invocation.Syntax.GetLocation(), id));
            }

            return;
        }

        if (method.Name == "Fixed" && method.IsStatic && Is(method.ContainingType, types.ElementSize) &&
            invocation.Arguments.Length == 1)
        {
            CheckNonNegative(context, invocation.Arguments[0].Value, "ElementSize.Fixed");
        }
        else if (method.Name == "Percent" && method.IsStatic && Is(method.ContainingType, types.ElementSize) &&
                 invocation.Arguments.Length == 1)
        {
            CheckFraction(context, invocation.Arguments[0].Value, "ElementSize.Percent");
        }
        else if (method.Name is "Rotate" or "Scale" or "Skew" or "Translate" or "At" &&
                 Is(method.ContainingType, types.ElementTransform))
        {
            // ElementTransform.Rotate(float.NaN) or .At(0.5f, float.PositiveInfinity) throws when made.
            foreach (IArgumentOperation argument in invocation.Arguments)
            {
                if (!argument.IsImplicit && argument.Parameter is not null)
                {
                    CheckFinite(context, argument.Value, $"ElementTransform.{method.Name} {argument.Parameter.Name}");
                }
            }
        }
        else if ((method.Name == "All" || method.Name == "Symmetric") && method.IsStatic &&
                 Is(method.ContainingType, types.ElementPadding))
        {
            foreach (IArgumentOperation argument in invocation.Arguments)
            {
                CheckSpacing(context, argument.Value, $"ElementPadding.{method.Name}");
            }
        }
    }

    private static void AnalyzeCreation(OperationAnalysisContext context, Types types)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        INamedTypeSymbol? type = creation.Type as INamedTypeSymbol;
        if (type is null)
        {
            return;
        }

        var values = new List<(string Name, IOperation Value)>();
        foreach (IArgumentOperation argument in creation.Arguments)
        {
            if (!argument.IsImplicit && argument.Parameter is not null)
            {
                values.Add((argument.Parameter.Name, argument.Value));
            }
        }

        CollectInitializer(creation.Initializer, values);
        CheckValues(context, types, type, values, creation);
    }

    private static void AnalyzeWith(OperationAnalysisContext context, Types types)
    {
        var with = (IWithOperation)context.Operation;
        if (with.Type is not INamedTypeSymbol type)
        {
            return;
        }

        var values = new List<(string Name, IOperation Value)>();
        CollectInitializer(with.Initializer, values);
        CheckValues(context, types, type, values, with);
    }

    private static void CollectInitializer(IObjectOrCollectionInitializerOperation? initializer,
        List<(string Name, IOperation Value)> values)
    {
        if (initializer is null)
        {
            return;
        }

        foreach (IOperation item in initializer.Initializers)
        {
            if (item is ISimpleAssignmentOperation { Target: IPropertyReferenceOperation property } assignment)
            {
                values.Add((property.Property.Name, assignment.Value));
            }
        }
    }

    private static void CheckValues(OperationAnalysisContext context, Types types, INamedTypeSymbol type,
        List<(string Name, IOperation Value)> values, IOperation creation)
    {
        if (Is(type, types.ElementBorder))
        {
            foreach ((string name, IOperation value) in values)
            {
                if (Same(name, "Width") || Same(name, "Radius"))
                {
                    CheckNonNegative(context, value, $"ElementBorder {Pascal(name)}");
                }
            }
        }
        else if (Is(type, types.ElementInteraction))
        {
            foreach ((string name, IOperation value) in values)
            {
                if (Same(name, "Radius"))
                {
                    CheckNonNegative(context, value, "ElementInteraction Radius");
                }
            }
        }
        else if (Is(type, types.ElementTransform))
        {
            foreach ((string name, IOperation value) in values)
            {
                if (Same(name, "originX") || Same(name, "originY"))
                {
                    CheckFinite(context, value, $"ElementTransform {name}");
                }
            }
        }
        else if (Is(type, types.ElementClip) || Is(type, types.ElementFloating))
        {
            foreach ((string name, IOperation value) in values)
            {
                if (Same(name, "OffsetX") || Same(name, "OffsetY"))
                {
                    CheckFinite(context, value, $"{type.Name} {Pascal(name)}");
                }
            }
        }
        else if (Is(type, types.ElementSize))
        {
            // new ElementSize(ElementSizeMode.Fixed, value) or new ElementSize(ElementSizeMode.Percent, fraction)
            IOperation? mode = values.FirstOrDefault(v => Same(v.Name, "Mode")).Value;
            IOperation? amount = values.FirstOrDefault(v => Same(v.Name, "Value")).Value;
            if (amount is not null && mode is { ConstantValue: { HasValue: true, Value: int modeValue } })
            {
                if (IsMode(types, "Fixed", modeValue))
                {
                    CheckNonNegative(context, amount, "ElementSize Fixed value");
                }
                else if (IsMode(types, "Percent", modeValue))
                {
                    CheckFraction(context, amount, "ElementSize Percent value");
                }
            }

            // ElementSize.Grow with { Min = 100, Max = 50 }
            IOperation? min = values.FirstOrDefault(v => Same(v.Name, "Min")).Value;
            IOperation? max = values.FirstOrDefault(v => Same(v.Name, "Max")).Value;
            bool minValid = min is null || CheckLimit(context, min, "ElementSize Min");
            bool maxValid = max is null || CheckLimit(context, max, "ElementSize Max");
            if (min is not null && max is not null && minValid && maxValid &&
                TryNumber(min, out double low) && TryNumber(max, out double high) && high > 0 && high < low)
            {
                ReportOption(context, max, $"ElementSize Max ({Format(high)}) must be 0 (no limit) or not below Min ({Format(low)})");
            }
        }
        else if (Is(type, types.ElementLayout))
        {
            foreach ((string name, IOperation value) in values)
            {
                if (Same(name, "AspectRatio") && TryNumber(value, out double ratio) && (!IsFinite(ratio) || ratio < 0))
                {
                    ReportOption(context, value, $"ElementLayout AspectRatio ({Format(ratio)}) must be a finite number of 0 or more");
                }
            }
        }
        else if (Is(type, types.ElementPadding))
        {
            foreach ((string name, IOperation value) in values)
            {
                CheckSpacing(context, value, $"ElementPadding {Pascal(name)}");
            }
        }
        else if (Is(type, types.TextStyle))
        {
            foreach ((string name, IOperation value) in values)
            {
                if (Same(name, "Family") && value.ConstantValue is { HasValue: true } family &&
                    (family.Value is null || (family.Value is string text && string.IsNullOrWhiteSpace(text))))
                {
                    Report(context, value, "TextStyle Family must name a font; an empty family fails when the text is measured or drawn");
                }
                else if (Same(name, "Size") && TryNumber(value, out double size) && (!IsFinite(size) || size <= 0))
                {
                    Report(context, value, $"TextStyle Size ({Format(size)}) must be a finite number above 0");
                }
                else if (Same(name, "Weight"))
                {
                    CheckWeight(context, value, "TextStyle Weight");
                }
            }
        }
        else if (Is(type, types.TextRun))
        {
            foreach ((string name, IOperation value) in values)
            {
                if (Same(name, "Start") && TryNumber(value, out double start) && start < 0)
                {
                    Report(context, value, $"TextRun Start ({Format(start)}) must be 0 or more");
                }
                else if (Same(name, "Length") && TryNumber(value, out double length) && length <= 0)
                {
                    Report(context, value, $"TextRun Length ({Format(length)}) must be above 0");
                }
                else if (Same(name, "Weight"))
                {
                    CheckWeight(context, value, "TextRun Weight");
                }
            }
        }
    }

    private static bool IsMode(Types types, string name, int value) =>
        types.ElementSizeMode?.GetMembers(name).OfType<IFieldSymbol>().FirstOrDefault() is { HasConstantValue: true } field &&
        Equals(field.ConstantValue, value);

    private static void CheckFraction(OperationAnalysisContext context, IOperation value, string what)
    {
        if (TryNumber(value, out double fraction) && (!IsFinite(fraction) || fraction < 0 || fraction > 1))
        {
            ReportOption(context, value, $"{what} ({Format(fraction)}) must be from 0 to 1, so 0.5 is half");
        }
    }

    private static bool CheckLimit(OperationAnalysisContext context, IOperation value, string what)
    {
        if (TryNumber(value, out double limit) && (!IsFinite(limit) || limit < 0))
        {
            ReportOption(context, value, $"{what} ({Format(limit)}) must be a finite number of 0 or more");
            return false;
        }

        return true;
    }

    private static void CheckSpacing(OperationAnalysisContext context, IOperation value, string what)
    {
        if (TryNumber(value, out double spacing) &&
            (!IsFinite(spacing) || spacing < 0 || spacing > 65535 || spacing != Math.Truncate(spacing)))
        {
            ReportOption(context, value, $"{what} ({Format(spacing)}) must be a whole number from 0 to 65535");
        }
    }

    private static void ReportOption(OperationAnalysisContext context, IOperation value, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(InvalidLayoutOptionRule, value.Syntax.GetLocation(), message));

    private static void CheckWeight(OperationAnalysisContext context, IOperation value, string what)
    {
        if (TryNumber(value, out double weight) && (weight < 1 || weight > 999))
        {
            Report(context, value, $"{what} ({Format(weight)}) must be from 1 through 999");
        }
    }

    private static void CheckNonNegative(OperationAnalysisContext context, IOperation value, string what)
    {
        if (TryNumber(value, out double number) && (!IsFinite(number) || number < 0))
        {
            Report(context, value, $"{what} ({Format(number)}) must be a finite number of 0 or more");
        }
    }

    private static void CheckFinite(OperationAnalysisContext context, IOperation value, string what)
    {
        if (TryNumber(value, out double number) && !IsFinite(number))
        {
            Report(context, value, $"{what} ({Format(number)}) must be a finite number");
        }
    }

    private static void Report(OperationAnalysisContext context, IOperation value, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(InvalidConstantValueRule, value.Syntax.GetLocation(), message));

    private static bool TryNumber(IOperation value, out double number)
    {
        number = 0;
        // A constant passed to a nullable parameter (TextRun.Weight is int?) arrives wrapped in a conversion.
        while (!value.ConstantValue.HasValue && value is IConversionOperation conversion)
        {
            value = conversion.Operand;
        }

        if (value.ConstantValue is not { HasValue: true, Value: { } constant })
        {
            return false;
        }

        switch (constant)
        {
            case float f: number = f; return true;
            case double d: number = d; return true;
            case int i: number = i; return true;
            case long l: number = l; return true;
            case short s: number = s; return true;
            case byte b: number = b; return true;
            case uint u: number = u; return true;
            case ushort us: number = us; return true;
            case decimal m: number = (double)m; return true;
            default: return false;
        }
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    private static string Format(double value) =>
        double.IsNaN(value) ? "NaN" :
        double.IsPositiveInfinity(value) ? "infinity" :
        double.IsNegativeInfinity(value) ? "negative infinity" :
        value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static bool Same(string name, string expected) => string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);

    private static string Pascal(string name) => name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);

    private static bool Is(ITypeSymbol? type, INamedTypeSymbol? expected) =>
        type is not null && expected is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, expected);

    private sealed class Types(
        INamedTypeSymbol uiBuilder,
        INamedTypeSymbol? elementSize,
        INamedTypeSymbol? elementSizeMode,
        INamedTypeSymbol? elementBorder,
        INamedTypeSymbol? elementInteraction,
        INamedTypeSymbol? elementClip,
        INamedTypeSymbol? elementFloating,
        INamedTypeSymbol? textStyle,
        INamedTypeSymbol? textRun,
        INamedTypeSymbol? elementLayout,
        INamedTypeSymbol? elementPadding,
        INamedTypeSymbol? elementTransform)
    {
        public INamedTypeSymbol UiBuilder { get; } = uiBuilder;
        public INamedTypeSymbol? ElementSize { get; } = elementSize;
        public INamedTypeSymbol? ElementSizeMode { get; } = elementSizeMode;
        public INamedTypeSymbol? ElementBorder { get; } = elementBorder;
        public INamedTypeSymbol? ElementInteraction { get; } = elementInteraction;
        public INamedTypeSymbol? ElementClip { get; } = elementClip;
        public INamedTypeSymbol? ElementFloating { get; } = elementFloating;
        public INamedTypeSymbol? TextStyle { get; } = textStyle;
        public INamedTypeSymbol? TextRun { get; } = textRun;
        public INamedTypeSymbol? ElementLayout { get; } = elementLayout;
        public INamedTypeSymbol? ElementPadding { get; } = elementPadding;
        public INamedTypeSymbol? ElementTransform { get; } = elementTransform;
    }
}
