using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Crossing.Analyzers;

/// <summary>
/// DUN010: <c>/</c>, <c>%</c>, <c>/=</c>, <c>%=</c>, <c>Math.DivRem</c> and the <c>DivRem</c> statics of the
/// signed integral types (<c>int.DivRem</c>, <c>long.DivRem</c>, ...) on signed integral types,
/// unless the result is a compile-time constant or the code is inside <c>Crossing.Core.IntMath</c> (matched
/// by type, not by path). DUN011: an <c>unchecked</c> expression or statement in any file but
/// the one named by the <c>CrossingWrappingArithmeticFile</c> build property, a path relative to the project folder
/// (DS11).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ArithmeticAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The MSBuild property naming the one file allowed to wrap, relative to the project folder.
    /// </summary>
    public const string WrappingArithmeticFileProperty = "CrossingWrappingArithmeticFile";

    private const string DivisionAdvice = "use IntMath.FloorDiv or IntMath.FloorMod";
    private const string IntMathName = "Crossing.Core.IntMath";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rules.Division, Rules.Unchecked);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze |
                                               GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeBinary, OperationKind.Binary);
        context.RegisterOperationAction(AnalyzeCompoundAssignment, OperationKind.CompoundAssignment);
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterCompilationStartAction(start =>
        {
            start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(
                "build_property." + WrappingArithmeticFileProperty,
                out var allowedFile);
            start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.ProjectDir",
                out var projectDir);
            var allowed = AllowedFile(allowedFile, projectDir);
            start.RegisterSyntaxNodeAction(
                c => AnalyzeUnchecked(c, allowed),
                SyntaxKind.UncheckedExpression,
                SyntaxKind.UncheckedStatement);
        });
    }

    private static AllowedPath? AllowedFile(string? property, string? projectDir)
    {
        if (string.IsNullOrWhiteSpace(property))
        {
            return null;
        }

        var relative = Normalize(property!.Trim());
        while (relative.StartsWith("./", StringComparison.Ordinal))
        {
            relative = relative.Substring(2);
        }

        relative = relative.TrimStart('/');
        if (relative.Length == 0)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(projectDir))
        {
            return new AllowedPath("/" + relative, anchored: false);
        }

        var root = Normalize(projectDir!.Trim()).TrimEnd('/');
        return new AllowedPath(root + "/" + relative, anchored: true);
    }

    private static void AnalyzeBinary(OperationAnalysisContext context)
    {
        var binary = (IBinaryOperation)context.Operation;
        if (binary.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder)
            || binary.OperatorMethod is not null
            || binary.ConstantValue.HasValue
            || !(IsSignedIntegral(binary.LeftOperand.Type) || IsSignedIntegral(binary.RightOperand.Type))
            || IsInsideIntMath(context.ContainingSymbol))
        {
            return;
        }

        Report(context, OperatorText(binary.OperatorKind, compound: false), binary.Type ?? binary.LeftOperand.Type);
    }

    private static void AnalyzeCompoundAssignment(OperationAnalysisContext context)
    {
        var compound = (ICompoundAssignmentOperation)context.Operation;
        if (compound.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder)
            || compound.OperatorMethod is not null
            || !(IsSignedIntegral(compound.Target.Type) || IsSignedIntegral(compound.Value.Type))
            || IsInsideIntMath(context.ContainingSymbol))
        {
            return;
        }

        Report(context, OperatorText(compound.OperatorKind, compound: true), compound.Target.Type);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        // Math.DivRem and the .NET 8 INumber statics int.DivRem, long.DivRem, ... are the same truncating division
        var owner = method.ContainingType;
        if (method.Name != "DivRem"
            || owner is null
            || !(owner.ToDisplayString() == "System.Math" || IsSignedIntegral(owner))
            || method.Parameters.Length == 0
            || !IsSignedIntegral(method.Parameters[0].Type)
            || invocation.Arguments.Take(2).All(a => a.Value.ConstantValue.HasValue)
            || IsInsideIntMath(context.ContainingSymbol))
        {
            return;
        }

        Report(context,
            owner.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + ".DivRem",
            method.Parameters[0].Type);
    }

    private static void AnalyzeUnchecked(SyntaxNodeAnalysisContext context, AllowedPath? allowed)
    {
        if (allowed is not null && allowed.Matches(Normalize(context.Node.SyntaxTree.FilePath)))
        {
            return;
        }

        var keyword = context.Node switch
        {
            CheckedExpressionSyntax expression => expression.Keyword,
            CheckedStatementSyntax statement => statement.Keyword,
            _ => default,
        };
        var advice = allowed is null
            ? "no file is named by " + WrappingArithmeticFileProperty +
              ", so wrapping arithmetic is not allowed anywhere"
            : "wrapping arithmetic belongs only in the file named by " + WrappingArithmeticFileProperty;
        context.ReportDiagnostic(Diagnostic.Create(Rules.Unchecked, keyword.GetLocation(), "unchecked", advice));
    }

    private static void Report(OperationAnalysisContext context, string construct, ITypeSymbol? type) =>
        context.ReportDiagnostic(Diagnostic.Create(
            Rules.Division,
            context.Operation.Syntax.GetLocation(),
            "signed " + construct + " on " + (type?.ToDisplayString() ?? "a signed integer"),
            DivisionAdvice));

    private static string OperatorText(BinaryOperatorKind kind, bool compound) =>
        (kind == BinaryOperatorKind.Divide ? "'/" : "'%") + (compound ? "='" : "'");

    /// <summary>
    /// True for sbyte, short, int, long and nint, and for their lifted <c>Nullable&lt;T&gt;</c> forms.
    /// </summary>
    private static bool IsSignedIntegral(ITypeSymbol? type) =>
        UnwrapNullable(type)?.SpecialType is SpecialType.System_SByte
            or SpecialType.System_Int16
            or SpecialType.System_Int32
            or SpecialType.System_Int64
            or SpecialType.System_IntPtr;

    private static ITypeSymbol? UnwrapNullable(ITypeSymbol? type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

    private static bool IsInsideIntMath(ISymbol? symbol)
    {
        for (var type = symbol as INamedTypeSymbol ?? symbol?.ContainingType;
             type is not null;
             type = type.ContainingType)
        {
            if (type.ToDisplayString() == IntMathName)
            {
                return true;
            }
        }

        return false;
    }

    private static string Normalize(string path) => path.Replace('\\', '/');

    private sealed class AllowedPath
    {
        private readonly string _path;
        private readonly bool _anchored;

        internal AllowedPath(string path, bool anchored)
        {
            _path = path;
            _anchored = anchored;
        }

        internal bool Matches(string normalizedFilePath) =>
            _anchored
                ? string.Equals(normalizedFilePath, _path, StringComparison.OrdinalIgnoreCase)
                : normalizedFilePath.EndsWith(_path, StringComparison.Ordinal);
    }
}