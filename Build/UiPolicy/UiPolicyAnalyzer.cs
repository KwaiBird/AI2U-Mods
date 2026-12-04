using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace AI2U.Build;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UiPolicyAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "AI2UUI001", "Use the shared UI contract", "{0}", "AI2U.UI",
        DiagnosticSeverity.Error, isEnabledByDefault: true, customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });
    private static readonly DiagnosticDescriptor Ownership = new(
        "AI2UUI003", "Preserve UI reference provenance", "{0}", "AI2U.UI",
        DiagnosticSeverity.Error, isEnabledByDefault: true, customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule, Ownership);

    private static bool TrustedMethod(ISymbol? symbol, AnalyzerConfigOptionsProvider options, string file, string type, params string[] methods)
    {
        if (symbol is not IMethodSymbol method || method.ContainingType.ToDisplayString() != type || !methods.Contains(method.Name) ||
            !options.GlobalOptions.TryGetValue("build_property.Ai2uUiSourceRoot", out var root)) return false;
        return method.DeclaringSyntaxReferences.Any(r => string.Equals(Path.GetFullPath(r.SyntaxTree.FilePath),
            Path.GetFullPath(Path.Combine(root, file)), StringComparison.OrdinalIgnoreCase));
    }
    private static bool ReferenceBoundary(IMethodSymbol method) =>
        method.ContainingType.ToDisplayString() == "AI2U.SharedUi.NativeUiReferences" && method.Name is "Ending" or "SelectionEnding" or "ReadEnding" ||
        method.ContainingType.ToDisplayString() == "AI2U.SharedUi.UiContent" && method.Name is "OwnedEnding" or "RegisterEndingClones";
    private static void RejectOwnership(OperationAnalysisContext context, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(Ownership, context.Operation.Syntax.GetLocation(), message));

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(InspectCreation, OperationKind.ObjectCreation);
        context.RegisterOperationAction(InspectCall, OperationKind.Invocation);
        context.RegisterOperationAction(InspectMethodReference, OperationKind.MethodReference);
        context.RegisterSyntaxNodeAction(InspectAssignment, SyntaxKind.SimpleAssignmentExpression,
            SyntaxKind.AddAssignmentExpression, SyntaxKind.SubtractAssignmentExpression);
        context.RegisterSymbolAction(InspectMethod, SymbolKind.Method);
    }

    private static bool Shared(SyntaxTree tree, AnalyzerConfigOptionsProvider options)
    {
        if (!options.GlobalOptions.TryGetValue("build_property.Ai2uUiSourceRoot", out var root)) return false;
        var path = Path.GetFullPath(tree.FilePath).Replace('\\', '/');
        var shared = Path.GetFullPath(root).Replace('\\', '/').TrimEnd('/') + "/";
        return path.StartsWith(shared, StringComparison.OrdinalIgnoreCase);
    }

    private static void InspectCreation(OperationAnalysisContext context)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (creation.Type?.ToDisplayString() == "AI2U.SharedUi.UiContent.OwnedEndingIcon" &&
            !TrustedMethod(context.ContainingSymbol, context.Options.AnalyzerConfigOptionsProvider, "UiContent.cs", "AI2U.SharedUi.UiContent", "RegisterEndingClones"))
            RejectOwnership(context, "Only the canonical clone registrar may issue owned ending references, including inside shared adapters.");
        if (Shared(context.Operation.Syntax.SyntaxTree, context.Options.AnalyzerConfigOptionsProvider)) return;
        if (creation.Type?.ToDisplayString() == "UnityEngine.GameObject")
            Report(context, "Create UI through UiContent.Root/Cache/Create so ownership is registered.");
        if (creation.Type?.ToDisplayString() == "UnityEngine.Texture2D")
            Report(context, "Load native UI pixels only through the shared native-reference catalog.");
    }

    private static void InspectCall(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.TargetMethod.ContainingType.ToDisplayString() == "AI2U.SharedUi.UiContent" && call.TargetMethod.Name == "RegisterEndingClones" &&
            !TrustedMethod(context.ContainingSymbol, context.Options.AnalyzerConfigOptionsProvider, "UiContent.cs", "AI2U.SharedUi.UiContent", "Clone", "CloneRoot"))
            RejectOwnership(context, "Clone provenance may only be registered by the canonical Clone/CloneRoot factories.");
        if (call.TargetMethod.ContainingType.ToDisplayString() == "AI2U.SharedUi.NativeUiReferences" && call.TargetMethod.Name == "ReadEnding" &&
            !TrustedMethod(context.ContainingSymbol, context.Options.AnalyzerConfigOptionsProvider, "NativeUiReferences.cs", "AI2U.SharedUi.NativeUiReferences", "Ending", "SelectionEnding"))
            RejectOwnership(context, "Raw ending fields must be read through the owned or host-validated catalog boundary.");
        if (Shared(context.Operation.Syntax.SyntaxTree, context.Options.AnalyzerConfigOptionsProvider)) return;
        if (Forbidden(call.TargetMethod))
            Report(context, "UI lifecycle, hierarchy and native assets must go through UiContent, UiModal or NativeUiReferences.");
    }

    private static void InspectMethodReference(OperationAnalysisContext context)
    {
        if (ReferenceBoundary(((IMethodReferenceOperation)context.Operation).Method))
            RejectOwnership(context, "Do not hide reference validation or provenance registration behind a delegate.");
        if (Shared(context.Operation.Syntax.SyntaxTree, context.Options.AnalyzerConfigOptionsProvider)) return;
        if (Forbidden(((IMethodReferenceOperation)context.Operation).Method))
            Report(context, "A UI lifecycle delegate must come from the shared UI API.");
    }

    private static bool Forbidden(IMethodSymbol method)
    {
        string type = method.ContainingType.ToDisplayString(), name = method.Name;
        bool hierarchy = type == "UnityEngine.Transform" &&
            name is "SetParent" or "SetSiblingIndex" or "SetAsFirstSibling" or "SetAsLastSibling";
        bool objects = type == "UnityEngine.Object" &&
            (name is "Instantiate" or "Destroy" or "DestroyImmediate" or "DontDestroyOnLoad" || name.StartsWith("FindObject"));
        bool visibility = type == "UnityEngine.GameObject" && name == "SetActive";
        bool assets = type == "UnityEngine.Resources" || type.StartsWith("UnityEngine.AssetBundle") ||
            (type == "UnityEngine.Sprite" && name == "Create") || type.StartsWith("UnityEngine.GUI") ||
            type.StartsWith("UnityEngine.UIElements.");
        bool component = name == "AddComponent" && (method.TypeArguments.Length == 0 || method.TypeArguments.Any(IsUiType));
        bool appearanceSource = type is "AI2U.SharedUi.NativeImageStyle" or "AI2U.SharedUi.NativeTextStyle" or "AI2U.SharedUi.NativeButtonStyle"
            && name is "Capture" or "Unpack" or "WithSlice";
        return hierarchy || objects || visibility || assets || component || appearanceSource;
    }

    private static bool IsUiType(ITypeSymbol type)
    {
        for (var current = type as INamedTypeSymbol; current != null; current = current.BaseType)
        {
            string name = current.ToDisplayString();
            if (name.StartsWith("UnityEngine.UI.") || name.StartsWith("TMPro.") ||
                name is "UnityEngine.RectTransform" or "UnityEngine.Canvas" or "UnityEngine.CanvasGroup")
                return true;
        }
        return false;
    }

    private static void InspectAssignment(SyntaxNodeAnalysisContext context)
    {
        if (Shared(context.Node.SyntaxTree, context.Options.AnalyzerConfigOptionsProvider)) return;
        var assignment = (AssignmentExpressionSyntax)context.Node;
        if (assignment.Left is not MemberAccessExpressionSyntax member) return;
        var symbol = context.SemanticModel.GetSymbolInfo(member).Symbol as IPropertySymbol;
        if (symbol == null) return;
        string ownerType = symbol.ContainingType.ToDisplayString();
        string receiverType = context.SemanticModel.GetTypeInfo(member.Expression).Type?.ToDisplayString() ?? "";
        if (ownerType is "UnityEngine.Canvas" or "UnityEngine.CanvasGroup" or "UnityEngine.UI.RectMask2D" ||
            (ownerType == "UnityEngine.Behaviour" && symbol.Name == "enabled" &&
                receiverType is "UnityEngine.Canvas" or "UnityEngine.CanvasGroup" or "UnityEngine.UI.RectMask2D") ||
            (ownerType == "UnityEngine.UI.MaskableGraphic" && symbol.Name == "maskable"))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, member.GetLocation(),
                "The shared UI layer owns Canvas ordering and CanvasGroup display permissions."));
            return;
        }
        bool rectProperty = ownerType == "UnityEngine.RectTransform";
        bool transformProperty = ownerType == "UnityEngine.Transform" &&
            context.SemanticModel.GetTypeInfo(member.Expression).Type?.ToDisplayString() == "UnityEngine.RectTransform";
        if (!rectProperty && !transformProperty) return;
        if (Validated(member.Expression, assignment, context.SemanticModel, context.Options.AnalyzerConfigOptionsProvider)) return;
        context.ReportDiagnostic(Diagnostic.Create(Rule, member.GetLocation(),
            "Validate owned content geometry with UiContent.Rect before writing RectTransform properties."));
    }

    private static bool Validated(ExpressionSyntax receiver, SyntaxNode use, SemanticModel model, AnalyzerConfigOptionsProvider options)
    {
        bool Validation(ExpressionSyntax? expression) =>
            expression is InvocationExpressionSyntax invocation &&
            model.GetSymbolInfo(invocation).Symbol is IMethodSymbol method &&
            method.ContainingType.ToDisplayString() == "AI2U.SharedUi.UiContent" && method.Name == "Rect" &&
            method.DeclaringSyntaxReferences.Any(source => Shared(source.SyntaxTree, options));
        if (Validation(receiver)) return true;
        if (receiver is not IdentifierNameSyntax identifier) return false;
        var local = model.GetSymbolInfo(identifier).Symbol as ILocalSymbol;
        if (local == null) return false;
        var scope = use.FirstAncestorOrSelf<BlockSyntax>();
        if (scope == null) return false;
        // Examine the most recent write, never an arbitrary earlier validation.
        foreach (var node in scope.DescendantNodes().Where(n => n.SpanStart < use.SpanStart)
            .OrderByDescending(n => n.SpanStart))
        {
            if (node is AssignmentExpressionSyntax write &&
                SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(write.Left).Symbol, local))
                return write.FirstAncestorOrSelf<BlockSyntax>() == scope && Validation(write.Right);
            if (node is VariableDeclaratorSyntax declaration &&
                SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(declaration), local))
                return declaration.FirstAncestorOrSelf<BlockSyntax>() == scope && Validation(declaration.Initializer?.Value);
        }
        return false;
    }

    private static void InspectMethod(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method.Name != "OnGUI") return;
        foreach (var source in method.DeclaringSyntaxReferences)
            if (!Shared(source.SyntaxTree, context.Options.AnalyzerConfigOptionsProvider))
                context.ReportDiagnostic(Diagnostic.Create(Rule, source.GetSyntax().GetLocation(),
                    "Register a shared UI surface instead of implementing a provider OnGUI overlay."));
    }
    private static void Report(OperationAnalysisContext context, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation(), message));
}
