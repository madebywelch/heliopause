using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Read metadata only. Never load Unity or execute the game or its fixtures.
static class Check
{
    record Lookup(string Kind, InvocationExpressionSyntax Call, ExpressionSyntax Receiver, ExpressionSyntax Name);
    record Helper(Lookup Lookup, int NameIndex, int? ParamsIndex);

    static Lookup Direct(InvocationExpressionSyntax call)
    {
        if (call.Expression is MemberAccessExpressionSyntax member &&
            member.Name.Identifier.ValueText is "GetField" or "GetProperty" or "GetMethod" or "GetNestedType" &&
            call.ArgumentList.Arguments.Count > 0)
            return new(member.Name.Identifier.ValueText, call, member.Expression, call.ArgumentList.Arguments[0].Expression);
        return null;
    }

    // Only wrappers forwarding one name to one lookup. Multiple lookups can be fallbacks.
    static Helper Wrapper(SyntaxNode method, SemanticModel model)
    {
        var lookups = method.DescendantNodes(n => n == method ||
            n is not LocalFunctionStatementSyntax and not AnonymousFunctionExpressionSyntax)
            .OfType<InvocationExpressionSyntax>()
            .Select(Direct).Where(x => x != null).Take(2).ToArray();
        if (lookups.Length != 1 || lookups[0].Name is not IdentifierNameSyntax name) return null;
        if (model.GetSymbolInfo(name).Symbol is not IParameterSymbol parameter ||
            !SymbolEqualityComparer.Default.Equals(parameter.ContainingSymbol, model.GetDeclaredSymbol(method))) return null;
        var parameters = ((IMethodSymbol)parameter.ContainingSymbol).Parameters;
        int? forwarded = null;
        if (lookups[0].Kind == "GetMethod" && parameters.Last().IsParams &&
            InvokeArgs(lookups[0]) is IdentifierNameSyntax id && id.Identifier.ValueText == parameters.Last().Name)
            forwarded = parameters.Length - 1;
        return new(lookups[0], parameter.Ordinal, forwarded);
    }

    static ExpressionSyntax InvokeArgs(Lookup lookup)
    {
        if (lookup.Call.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Invoke" } invoke &&
            invoke.Parent is InvocationExpressionSyntax call && call.ArgumentList.Arguments.Count == 2)
            return call.ArgumentList.Arguments[1].Expression;
        return null;
    }

    static int? ArrayLength(ExpressionSyntax args) => args switch
    {
        LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NullLiteralExpression) => 0,
        ArrayCreationExpressionSyntax { Initializer: {} init } => init.Expressions.Count,
        ImplicitArrayCreationExpressionSyntax array => array.Initializer.Expressions.Count,
        _ => null
    };

    static INamedTypeSymbol Target(SemanticModel model, ExpressionSyntax receiver)
    {
        if (receiver is IdentifierNameSyntax id && model.GetSymbolInfo(id).Symbol is ILocalSymbol local &&
            local.DeclaringSyntaxReferences.Single().GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: TypeOfExpressionSyntax type })
        {
            // A local alias is useful only while it still denotes the original type.
            var scope = type.FirstAncestorOrSelf<BlockSyntax>();
            if (scope == null || scope.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                .Any(a => a.Left is IdentifierNameSyntax left && left.Identifier.ValueText == id.Identifier.ValueText)) return null;
            receiver = type;
        }
        return receiver is TypeOfExpressionSyntax t ? model.GetTypeInfo(t.Type).Type as INamedTypeSymbol : null;
    }

    static bool Matches(INamedTypeSymbol type, string kind, string name, int? count)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers(name))
                if (kind switch
                {
                    "GetField" => member is IFieldSymbol,
                    "GetProperty" => member is IPropertySymbol,
                    "GetNestedType" => member is INamedTypeSymbol,
                    "GetMethod" => member is IMethodSymbol method && (count == null || method.Parameters.Length == count),
                    _ => false
                }) return true;
            if (kind == "GetNestedType") break;
        }
        return false;
    }

    static int Main(string[] args)
    {
        var game = MetadataReference.CreateFromFile(args[0]);
        var options = new CSharpParseOptions(preprocessorSymbols: new[] { "UNITY_EDITOR" });
        var trees = Directory.GetFiles(args[1], "*.cs", SearchOption.AllDirectories).OrderBy(p => p)
            .Select(p => CSharpSyntaxTree.ParseText(File.ReadAllText(p), options, p)).ToArray();
        if (trees.Length == 0) throw new InvalidOperationException("No test sources in " + args[1]);
        var compilation = CSharpCompilation.Create("Checks", trees,
            new[] { game, MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, metadataImportOptions: MetadataImportOptions.All));
        var assembly = (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(game);
        var wrappers = new Dictionary<IMethodSymbol, Helper>(SymbolEqualityComparer.Default);
        var names = new HashSet<string>();
        var models = trees.ToDictionary(t => t, t => compilation.GetSemanticModel(t, ignoreAccessibility: true));
        foreach (var (tree, model) in models)
        {
            foreach (var method in tree.GetRoot().DescendantNodes().Where(n => n is MethodDeclarationSyntax or LocalFunctionStatementSyntax))
                if (Wrapper(method, model) is Helper helper && model.GetDeclaredSymbol(method) is IMethodSymbol symbol)
                {
                    wrappers[symbol] = helper;
                    names.Add(symbol.Name);
                }
        }

        int passed = 0, skipped = 0, failed = 0;
        foreach (var (tree, model) in models)
        {
            foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var lookup = Direct(call);
                var name = lookup?.Name;
                int? count = null;
                if (lookup == null)
                {
                    var simple = (call.Expression as MemberAccessExpressionSyntax)?.Name ?? call.Expression as SimpleNameSyntax;
                    if (simple == null || !names.Contains(simple.Identifier.ValueText)) continue;
                    if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol symbol) continue;
                    if (!wrappers.TryGetValue(symbol.OriginalDefinition, out var helper)) continue;
                    var values = call.ArgumentList.Arguments;
                    if (values.Any(v => v.NameColon != null) || values.Count <= helper.NameIndex) { skipped++; continue; }
                    lookup = helper.Lookup;
                    name = values[helper.NameIndex].Expression;
                    if (helper.ParamsIndex is int start)
                    {
                        count = values.Count - start;
                        if (count == 1 && model.GetTypeInfo(values[start].Expression).ConvertedType is IArrayTypeSymbol)
                            count = ArrayLength(values[start].Expression);
                    }
                }
                else if (lookup.Kind == "GetMethod") count = ArrayLength(InvokeArgs(lookup));

                var source = models[lookup.Receiver.SyntaxTree];
                var target = Target(source, lookup.Receiver);
                // A GetType wrapper has a fixed receiver only for a sealed argument.
                if (lookup.Receiver is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax
                    { Name.Identifier.ValueText: "GetType", Expression: IdentifierNameSyntax instance } } &&
                    source.GetSymbolInfo(instance).Symbol is IParameterSymbol parameter &&
                    !ReferenceEquals(call, lookup.Call) && parameter.Ordinal < call.ArgumentList.Arguments.Count &&
                    model.GetTypeInfo(call.ArgumentList.Arguments[parameter.Ordinal].Expression).Type is INamedTypeSymbol { IsSealed: true } exact)
                    target = exact;
                // Some suites add partial classes to the game. Roslyn binds typeof to
                // that source fragment, so check its full name in the built assembly.
                if (target?.ContainingAssembly == compilation.Assembly)
                {
                    var path = target.MetadataName;
                    while (target.ContainingType != null)
                    {
                        target = target.ContainingType;
                        path = target.MetadataName + "+" + path;
                    }
                    var ns = target.ContainingNamespace;
                    target = assembly.GetTypeByMetadataName(ns.IsGlobalNamespace ? path : ns + "." + path);
                }
                if (target == null || !SymbolEqualityComparer.Default.Equals(target.ContainingAssembly, assembly) ||
                    name is not LiteralExpressionSyntax { Token.Value: string text })
                {
                    skipped++;
                    continue;
                }
                if (Matches(target, lookup.Kind, text, count)) { passed++; continue; }
                var line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                var arity = count.HasValue ? $" with {count} arguments" : "";
                Console.WriteLine($"Tools/Tests/{Path.GetRelativePath(args[1], tree.FilePath)}:{line}: {lookup.Kind} failed on {target} for '{text}'{arity}");
                failed++;
            }
        }
        if (args.Contains("--stats")) Console.WriteLine($"{passed} matched, {failed} failed, {skipped} skipped");
        return failed == 0 ? 0 : 1;
    }
}
