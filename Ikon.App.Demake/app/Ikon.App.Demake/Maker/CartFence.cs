using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Ikon.App.Demake;

/// <summary>
/// What a made game may be written with. The source comes from a language model that a visitor instructed, so
/// nothing in it is trusted. The check reads the parsed source and what the compiler bound each part of it to,
/// never the text: a game has no attributes, no namespaces, no code the compiler does not check, and every type
/// and member it uses, names or gets as a value is on the lists below.
/// </summary>
/// <remarks>
/// This keeps a game from reaching the computer. It does not make it safe to run a stranger's game inside the
/// server: see <see cref="CartGuard"/> for what cannot be bounded there.
/// </remarks>
internal static class CartFence
{
    private const string ChipNamespace = "Ikon.App.Demake";

    // Each type is listed by name, because the built-in games, the guard and the app's own records are in the same namespace and a game must not use them
    private static readonly HashSet<string> ChipTypes =
    [
        "Adsr", "AskStatus", "Blend", "Cart", "CartSlot", "Chip", "Demake64", "FormOp", "FormShape", "Fx", "Ink", "LayerSpec", "Pad", "Phoneme",
        "Surface", "Tex", "TexBlend", "TexField", "TexPreset", "Voice", "VoxChorus", "VoxChorusProgram", "VoxFilter", "VoxFx", "VoxFxKind",
        "VoxFxSlot", "VoxInstrument", "VoxReverb", "VoxReverbProgram", "VoxTracker", "VoxWave"
    ];

    private static readonly HashSet<string> AllowedNamespaces = ["System.Collections.Generic", "System.Linq"];

    private static readonly HashSet<string> AllowedSystemTypes =
    [
        "System.Action", "System.ArgumentException", "System.Array", "System.BitConverter", "System.Boolean", "System.Byte",
        "System.Char", "System.CharEnumerator", "System.Comparison", "System.Convert", "System.Decimal", "System.Double", "System.Enum",
        "System.Exception", "System.Func", "System.HashCode", "System.IComparable", "System.IEquatable", "System.Index", "System.Int16",
        "System.Int32", "System.Int64", "System.InvalidOperationException", "System.Math", "System.MathF", "System.Memory",
        "System.MidpointRounding", "System.Nullable", "System.Object", "System.Predicate", "System.Random", "System.Range",
        "System.ReadOnlyMemory", "System.ReadOnlySpan", "System.SByte", "System.Single", "System.Span", "System.String",
        "System.StringComparison", "System.StringSplitOptions", "System.Tuple", "System.UInt16", "System.UInt32", "System.UInt64",
        "System.ValueTuple", "System.ValueType", "System.Void", "System.Text.StringBuilder"
    ];

    // GetType leads from any value to reflection. The sequences never end, and nothing in them counts steps.
    // An interned text is never freed. A stack trace names the server's files.
    private static readonly HashSet<string> RefusedMembers = ["GetType", "InfiniteSequence", "Sequence", "Intern", "IsInterned", "StackTrace", "TargetSite", "Source"];

    private static readonly SyntaxKind[] RefusedWords =
    [
        SyntaxKind.ExternKeyword, SyntaxKind.UnsafeKeyword, SyntaxKind.StackAllocKeyword, SyntaxKind.FixedKeyword, SyntaxKind.SizeOfKeyword,
        SyntaxKind.TypeOfKeyword, SyntaxKind.AsyncKeyword, SyntaxKind.AwaitKeyword, SyntaxKind.LockKeyword, SyntaxKind.MakeRefKeyword,
        SyntaxKind.RefTypeKeyword, SyntaxKind.RefValueKeyword, SyntaxKind.ArgListKeyword, SyntaxKind.UsingKeyword, SyntaxKind.NamespaceKeyword,
        SyntaxKind.VolatileKeyword
    ];

    /// <summary>What can be told from how the game is written, before anything in it is bound.</summary>
    /// <exception cref="ArgumentException">The game is written with something a game does not need.</exception>
    public static void CheckSyntax(SyntaxTree tree)
    {
        var root = (CompilationUnitSyntax)tree.GetRoot();

        foreach (var member in root.Members)
        {
            if (member is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
            {
                throw new ArgumentException(member is BaseNamespaceDeclarationSyntax
                    ? "A game declares no namespace. Define its classes at the top level."
                    : "A game is only classes, structs, records, enums, interfaces and delegates. Nothing else stands at the top level.");
            }
        }

        if (root.Usings.Count > 0 || root.Externs.Count > 0)
        {
            throw new ArgumentException("A game declares no using directives. The chip, collections and LINQ are already in reach.");
        }

        foreach (var part in root.DescendantNodesAndTokens(descendIntoTrivia: true))
        {
            if (part.AsNode() is { } node)
            {
                CheckNode(node);
            }
            else if (Array.IndexOf(RefusedWords, part.AsToken().Kind()) >= 0)
            {
                throw new ArgumentException($"A game cannot use '{part.AsToken().Text}'");
            }
        }
    }

    private static void CheckNode(SyntaxNode node)
    {
        var refused = node switch
        {
            AttributeListSyntax => "an attribute. Write the game without any [...] on its types and members",
            DirectiveTriviaSyntax => "a # directive",
            PointerTypeSyntax or FunctionPointerTypeSyntax => "a pointer",
            DestructorDeclarationSyntax => "a finalizer",
            QueryExpressionSyntax => "a from ... select query. Write it with Where, Select and the other LINQ methods",
            _ => null
        };

        if (refused != null)
        {
            throw new ArgumentException($"A game cannot have {refused}");
        }
    }

    /// <summary>Everything the compiler bound in the game: each name, each call, each value and each declared type.</summary>
    /// <exception cref="ArgumentException">The game uses, or gets a value of, something that is not on the lists.</exception>
    public static void CheckSymbols(CSharpCompilation compilation, SyntaxTree tree)
    {
        var model = compilation.GetSemanticModel(tree);
        var carts = 0;

        foreach (var node in tree.GetRoot().DescendantNodes())
        {
            var bound = model.GetSymbolInfo(node);
            CheckSymbol(bound.Symbol, compilation);

            foreach (var candidate in bound.CandidateSymbols)
            {
                CheckSymbol(candidate, compilation);
            }

            if (node is ExpressionSyntax)
            {
                var value = model.GetTypeInfo(node);
                CheckType(value.Type, compilation);

                // The compiler reports the collection of a foreach as converted to IEnumerable, although the code it writes doesn't convert it
                if (node.Parent is not CommonForEachStatementSyntax loop || loop.Expression != node)
                {
                    CheckType(value.ConvertedType, compilation);
                }
            }

            switch (node)
            {
                case CommonForEachStatementSyntax walk:
                {
                    var walked = model.GetForEachStatementInfo(walk);
                    // The type of the collection was checked above, as the type of an expression. A GetEnumerator that is an extension method was not, so it is checked here
                    if (walked.GetEnumeratorMethod is { IsExtensionMethod: true } added)
                    {
                        CheckSymbol(added, compilation);
                    }

                    CheckType(walked.ElementType, compilation);
                    break;
                }

                case AssignmentExpressionSyntax assignment when !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && IsSize(model.GetSymbolInfo(assignment.Left).Symbol):
                {
                    throw new ArgumentException($"A game sets {assignment.Left} with = only");
                }

                case ClassDeclarationSyntax type when model.GetDeclaredSymbol(type) is { } declared && DerivesFromCart(declared):
                {
                    carts++;
                    break;
                }
            }
        }

        if (carts != 1)
        {
            throw new ArgumentException("A game has exactly one class that derives from Cart");
        }
    }

    /// <summary>A property of the framework that makes something as long as the number it is given.</summary>
    internal static bool IsSize(ISymbol? symbol) =>
        symbol is IPropertySymbol { Name: "Length" or "Capacity", Type.SpecialType: SpecialType.System_Int32 } && !symbol.Locations.Any(l => l.IsInSource);

    private static bool DerivesFromCart(INamedTypeSymbol type)
    {
        for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
        {
            if (parent.Name == "Cart" && parent.ContainingNamespace.ToDisplayString() == ChipNamespace)
            {
                return true;
            }
        }

        return false;
    }

    private static void CheckSymbol(ISymbol? symbol, CSharpCompilation compilation)
    {
        switch (symbol)
        {
            case ITypeSymbol type:
            {
                CheckType(type, compilation);
                break;
            }

            case IMethodSymbol method:
            {
                var declared = method.ReducedFrom ?? method;
                CheckMember(declared, compilation);
                CheckType(declared.ReturnType, compilation);

                foreach (var parameter in declared.Parameters)
                {
                    CheckType(parameter.Type, compilation);
                }

                foreach (var argument in declared.TypeArguments)
                {
                    CheckType(argument, compilation);
                }

                // A game's own Random would play differently each time, so it uses the chip's
                if (declared is { MethodKind: MethodKind.Constructor, ContainingType: { Name: "Random", ContainingNamespace.Name: "System" } })
                {
                    throw new ArgumentException("A game cannot make a Random. It uses chip.Rnd.");
                }

                break;
            }

            case IPropertySymbol property:
            {
                CheckMember(property, compilation);
                CheckType(property.Type, compilation);

                if (property is { Name: "Shared", ContainingType.Name: "Random" })
                {
                    throw new ArgumentException("A game cannot use Random.Shared. It uses chip.Rnd.");
                }

                break;
            }

            case IFieldSymbol field:
            {
                CheckMember(field, compilation);
                CheckType(field.Type, compilation);
                break;
            }

            case IEventSymbol happened:
            {
                CheckMember(happened, compilation);
                CheckType(happened.Type, compilation);
                break;
            }

            case ILocalSymbol local:
            {
                CheckType(local.Type, compilation);
                break;
            }

            case IParameterSymbol parameter:
            {
                CheckType(parameter.Type, compilation);
                break;
            }
        }
    }

    private static void CheckMember(ISymbol member, CSharpCompilation compilation)
    {
        if (member.ContainingType is not { } owner)
        {
            return;
        }

        CheckType(owner, compilation);

        if (!IsOwn(owner, compilation) && owner.ContainingNamespace.ToDisplayString() != ChipNamespace && RefusedMembers.Contains(member.Name))
        {
            throw new ArgumentException($"A game cannot use {member.ToDisplayString()}");
        }
    }

    private static void CheckType(ITypeSymbol? type, CSharpCompilation compilation)
    {
        switch (type)
        {
            case null or ITypeParameterSymbol or IErrorTypeSymbol:
            {
                return;
            }

            case IArrayTypeSymbol array:
            {
                CheckType(array.ElementType, compilation);
                return;
            }

            case INamedTypeSymbol named when type.TypeKind != TypeKind.Dynamic:
            {
                foreach (var argument in named.TypeArguments)
                {
                    CheckType(argument, compilation);
                }

                if (named.IsTupleType)
                {
                    return;
                }

                var outer = named;

                while (outer.ContainingType != null)
                {
                    outer = outer.ContainingType;
                }

                if (!IsOwn(outer, compilation) && !IsListed(outer))
                {
                    throw new ArgumentException($"A game cannot use {named.ToDisplayString()}");
                }

                return;
            }

            default:
            {
                // Pointers, function pointers and dynamic
                throw new ArgumentException($"A game cannot use {type.ToDisplayString()}");
            }
        }
    }

    private static bool IsOwn(INamedTypeSymbol type, CSharpCompilation compilation) =>
        SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly);

    private static bool IsListed(INamedTypeSymbol type)
    {
        var space = type.ContainingNamespace.ToDisplayString();
        return space == ChipNamespace ? ChipTypes.Contains(type.Name) : AllowedNamespaces.Contains(space) || AllowedSystemTypes.Contains($"{space}.{type.Name}");
    }
}
