using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace ScratchGround.Kit.Analyzers;

/// <summary>
/// Opt-in Roslyn guidance analyzer shipped with <c>ScratchGround.Kit</c>. Emits quiet, suppressible warnings for
/// common Kit UX and usage pitfalls without blocking custom app patterns.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class KitUxRulesAnalyzer : DiagnosticAnalyzer
{
    public const string AvoidCyclingChoiceButtonId = "SGKIT001";
    public const string IconOnlyButtonNeedsNameId = "SGKIT002";
    public const string StatefulKitObjectInDescribeId = "SGKIT003";

    private const string UxCategory = "ScratchGround.Kit.Ux";
    private const string UsageCategory = "ScratchGround.Kit.Usage";

    public static readonly DiagnosticDescriptor AvoidCyclingChoiceButtonRule = new(
        id: AvoidCyclingChoiceButtonId,
        title: "Prefer KitSelect or KitButtons.Segmented over cycling option buttons",
        messageFormat: "'{0}' appears to cycle through choices on click; consider KitSelect (for 3+ options or modes) or KitButtons.Segmented (for 2–3 visible options)",
        category: UxCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Buttons that cycle blindly through hidden options are hard to discover. Use KitSelect to open a dropdown or bottom sheet, or KitButtons.Segmented for a small visible set.");

    public static readonly DiagnosticDescriptor IconOnlyButtonNeedsNameRule = new(
        id: IconOnlyButtonNeedsNameId,
        title: "Icon-only KitButton should set Name for tests, MCP and accessibility",
        messageFormat: "Icon-only KitButton '{0}' has no Label or Name; set Name so HeadlessApp, ScratchGround.Mcp and screen readers can identify it",
        category: UxCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Icon-only buttons have no text child for semantic naming. Setting KitButton.Name makes them addressable by role and name.");

    public static readonly DiagnosticDescriptor StatefulKitObjectInDescribeRule = new(
        id: StatefulKitObjectInDescribeId,
        title: "Retain stateful Kit controllers across frames instead of allocating in Describe",
        messageFormat: "Instantiating '{0}' inside '{1}' resets its state every frame; store it in a field and reuse it across frames",
        category: UsageCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "KitOverlays, KitPopups, KitFields, KitPointer, KitScrollView, KitScrollbar, KitTooltips, KitNotices and KitPalette keep state across frames.");

    private static readonly ImmutableHashSet<string> StatefulKitTypes = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "ScratchGround.Kit.KitOverlays",
        "ScratchGround.Kit.KitPopups",
        "ScratchGround.Kit.KitFields",
        "ScratchGround.Kit.KitPointer",
        "ScratchGround.Kit.KitScrollView",
        "ScratchGround.Kit.KitScrollbar",
        "ScratchGround.Kit.KitTooltips",
        "ScratchGround.Kit.KitNotices",
        "ScratchGround.Kit.KitPalette");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            AvoidCyclingChoiceButtonRule,
            IconOnlyButtonNeedsNameRule,
            StatefulKitObjectInDescribeRule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext startContext)
    {
        INamedTypeSymbol? kitButtons = startContext.Compilation.GetTypeByMetadataName("ScratchGround.Kit.KitButtons");
        INamedTypeSymbol? kitButton = startContext.Compilation.GetTypeByMetadataName("ScratchGround.Kit.KitButton");
        if (kitButtons is null && kitButton is null)
        {
            return;
        }

        startContext.RegisterOperationAction(ctx => AnalyzeInvocation(ctx, kitButtons), OperationKind.Invocation);
        startContext.RegisterOperationAction(ctx => AnalyzeObjectCreation(ctx, kitButton), OperationKind.ObjectCreation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol? kitButtons)
    {
        if (kitButtons is null || context.Operation is not IInvocationOperation invocation)
        {
            return;
        }

        if (!SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType, kitButtons))
        {
            return;
        }

        if (invocation.TargetMethod.Name != "Pill")
        {
            return;
        }

        string? action = null;
        string? id = null;
        bool labelIsEnumToString = false;

        foreach (IArgumentOperation arg in invocation.Arguments)
        {
            string? paramName = arg.Parameter?.Name;
            if (paramName is "action" or "id" && arg.Value.ConstantValue is { HasValue: true, Value: string s })
            {
                if (paramName == "action") action = s;
                else id = s;
            }
            else if (paramName == "label" && IsEnumToString(arg.Value))
            {
                labelIsEnumToString = true;
            }
        }

        if (LooksLikeCyclingAction(action) || LooksLikeCyclingAction(id) || labelIsEnumToString)
        {
            string display = action ?? id ?? "KitButtons.Pill";
            context.ReportDiagnostic(Diagnostic.Create(AvoidCyclingChoiceButtonRule, invocation.Syntax.GetLocation(), display));
        }
    }

    private static void AnalyzeObjectCreation(OperationAnalysisContext context, INamedTypeSymbol? kitButton)
    {
        if (context.Operation is not IObjectCreationOperation creation || creation.Type is not INamedTypeSymbol createdType)
        {
            return;
        }

        // SGKIT002: Icon-only KitButton without Label or Name.
        if (kitButton is not null && SymbolEqualityComparer.Default.Equals(createdType, kitButton))
        {
            bool hasIcon = false;
            bool hasLabel = false;
            bool hasName = false;
            if (creation.Initializer is not null)
            {
                foreach (IOperation init in creation.Initializer.Initializers)
                {
                    if (init is ISimpleAssignmentOperation { Target: IPropertyReferenceOperation prop } assign)
                    {
                        bool isNullLiteral = assign.Value.ConstantValue is { HasValue: true, Value: null };
                        if (!isNullLiteral)
                        {
                            if (prop.Property.Name == "Icon") hasIcon = true;
                            else if (prop.Property.Name == "Label") hasLabel = true;
                            else if (prop.Property.Name == "Name") hasName = true;
                        }
                    }
                }
            }

            if (hasIcon && !hasLabel && !hasName)
            {
                string action = creation.Arguments.Length > 0 &&
                                creation.Arguments[0].Value.ConstantValue is { HasValue: true, Value: string s }
                    ? s
                    : "button";
                context.ReportDiagnostic(Diagnostic.Create(IconOnlyButtonNeedsNameRule, creation.Syntax.GetLocation(), action));
            }

            return;
        }

        // SGKIT003: Stateful Kit controller instantiated unconditionally inside Describe.
        string fullName = createdType.ToDisplayString();
        if (!StatefulKitTypes.Contains(fullName))
        {
            return;
        }

        if (context.ContainingSymbol is IMethodSymbol method &&
            method.Name.StartsWith("Describe", StringComparison.Ordinal) &&
            !IsGuardedFieldInitialization(creation))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                StatefulKitObjectInDescribeRule,
                creation.Syntax.GetLocation(),
                createdType.Name,
                method.Name));
        }
    }

    private static bool LooksLikeCyclingAction(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return value!.StartsWith("cycle-", StringComparison.OrdinalIgnoreCase) ||
               value.StartsWith("cycle_", StringComparison.OrdinalIgnoreCase) ||
               value.StartsWith("cycle:", StringComparison.OrdinalIgnoreCase) ||
               value.StartsWith("next-", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value, "toggle-mode", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsEnumToString(IOperation op)
    {
        while (op is IConversionOperation conv)
        {
            op = conv.Operand;
        }

        return op is IInvocationOperation
        {
            TargetMethod.Name: "ToString",
            Instance.Type.TypeKind: TypeKind.Enum
        };
    }

    private static bool IsGuardedFieldInitialization(IOperation creation)
    {
        IOperation? current = creation.Parent;
        while (current is not null)
        {
            if (current is ICoalesceAssignmentOperation or IConditionalOperation)
            {
                return true;
            }

            if (current is ISimpleAssignmentOperation { Target: IFieldReferenceOperation or IPropertyReferenceOperation })
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }
}
