using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Crossing.Analyzers;

/// <summary>
/// DUN012 (DS1, SV 4.2): an invocation of, or method-group reference to, <c>Dungeon.Core.KeyAlgebra.Derive</c>,
/// <c>Dungeon.Core.KeyAlgebra.H</c> or <c>Dungeon.Core.DrawStream.Open</c> in any file not named by the
/// <c>DungeonKeyDerivationFiles</c> build property: <c>;</c>- (or <c>|</c>-) separated paths relative to the project folder, matched
/// as the DUN011 file is. Matching is by symbol, so <c>using static</c> and aliases do not hide a call.
/// <c>LabelId</c>, <c>Draw</c>, <c>Bound</c> and <c>Mix</c> stay allowed.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class KeyDerivationAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The MSBuild property naming the files allowed to derive keys and open streams raw.
    /// </summary>
    public const string KeyDerivationFilesProperty = "DungeonKeyDerivationFiles";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rules.KeyDerivation);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        // Generated code is Core code too; only the generated handle file is exempt, and only by name.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze |
                                               GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            options.TryGetValue("build_property." + KeyDerivationFilesProperty, out var files);
            options.TryGetValue("build_property.ProjectDir", out var projectDir);
            var allowed = ProjectPath.AllowedList(files, projectDir);
            start.RegisterOperationAction(
                c => Analyze(c, ((IInvocationOperation)c.Operation).TargetMethod, allowed),
                OperationKind.Invocation);
            start.RegisterOperationAction(
                c => Analyze(c, ((IMethodReferenceOperation)c.Operation).Method, allowed),
                OperationKind.MethodReference);
            start.RegisterOperationAction(
                c => Report(c, IsDrawStream(c.Operation.Type) ? "new DrawStream" : null, allowed),
                OperationKind.ObjectCreation);
            start.RegisterOperationAction(
                c => Report(c, IsDrawStream(c.Operation.Type) ? "default(DrawStream)" : null, allowed),
                OperationKind.DefaultValue);
            start.RegisterOperationAction(
                c => Report(c, IsDrawStream(((IWithOperation)c.Operation).Operand.Type) ? "DrawStream with" : null,
                    allowed),
                OperationKind.With);
        });
    }

    private static void Analyze(OperationAnalysisContext context,
        IMethodSymbol method,
        IReadOnlyList<ProjectPath> allowed) =>
        Report(context, BannedMember(method), allowed);

    private static bool IsDrawStream(ITypeSymbol? type) =>
        type?.OriginalDefinition.ToDisplayString() == "Crossing.Core.DrawStream";

    private static void Report(OperationAnalysisContext context, string? member, IReadOnlyList<ProjectPath> allowed)
    {
        if (member is null)
        {
            return;
        }

        var filePath = context.Operation.Syntax.SyntaxTree.FilePath;
        if (allowed.Any(path => path.Matches(filePath)))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rules.KeyDerivation, context.Operation.Syntax.GetLocation(),
            member));
    }

    /// <summary>
    /// The banned member's display name (<c>KeyAlgebra.Derive</c>, ...), or null when it is allowed.
    /// </summary>
    private static string? BannedMember(IMethodSymbol method)
    {
        var owner = method.ContainingType?.OriginalDefinition.ToDisplayString();
        return (owner, method.Name) switch
        {
            ("Crossing.Core.KeyAlgebra", "Derive") => "KeyAlgebra.Derive",
            ("Crossing.Core.KeyAlgebra", "H") => "KeyAlgebra.H",
            ("Crossing.Core.KeyAlgebra", "Absorb") => "KeyAlgebra.Absorb",
            ("Crossing.Core.DrawStream", "Open") => "DrawStream.Open",
            _ => null,
        };
    }
}