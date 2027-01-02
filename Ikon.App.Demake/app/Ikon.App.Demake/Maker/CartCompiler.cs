using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Ikon.App.Demake;

/// <summary>A runtime-compiled cartridge: the loaded type plus its shelf metadata.</summary>
internal sealed class CompiledCart
{
    public required Type Type { get; init; }

    public required string Id { get; init; }

    public required string Title { get; init; }


    public required string Blurb { get; init; }

    public Cart Instantiate() => CartGuard.Run(() => (Cart)Activator.CreateInstance(Type)!);
}

/// <summary>
/// Compiles a game's C# source while the app runs. The source comes from a language
/// model that a visitor instructed, so it is not trusted: <see cref="CartFence"/> refuses
/// whatever is not plain C#, collections, maths, text and the console's own chips. The game that runs also
/// has a call to <see cref="CartGuard"/> in every loop and function, which stops one that never ends.
/// </summary>
internal static class CartCompiler
{
    /// <summary>The one floppy: cart source may not exceed 880 KB.</summary>
    public const int MaxSourceBytes = 880 * 1024;

    private const int MostIdLetters = 32;
    private const int MostTitleLetters = 40;
    private const int MostBlurbLetters = 160;

    // A released version of the language, so that what counts as safe code is what it has been for years
    private static readonly CSharpParseOptions Language = new(LanguageVersion.CSharp13);

    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(BuildReferences);

    public static CompiledCart Compile(string source)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(source) > MaxSourceBytes)
        {
            throw new ArgumentException("The cart does not fit on one 880 KB floppy");
        }

        var globalUsings = CSharpSyntaxTree.ParseText(
            "global using System;\nglobal using System.Collections.Generic;\nglobal using System.Linq;\nglobal using Ikon.App.Demake;\n", Language);
        var cartTree = CSharpSyntaxTree.ParseText(source, Language);
        CartFence.CheckSyntax(cartTree);

        var compilation = CSharpCompilation.Create(
            $"demake-cart-{Guid.NewGuid():N}",
            [globalUsings, cartTree],
            References.Value,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Disable,
                allowUnsafe: false,
                optimizationLevel: OptimizationLevel.Release));

        CartFence.CheckSymbols(compilation, cartTree);

        // The errors are read from the source as it was written, because the model that repairs it knows only that
        Refuse(compilation.GetDiagnostics());
        var guarded = CartGuardWriter.Guarded(compilation.GetSemanticModel(cartTree), cartTree);
        using var stream = new MemoryStream();
        Refuse(compilation.ReplaceSyntaxTree(cartTree, guarded).Emit(stream).Diagnostics);

        stream.Position = 0;
        var context = new CartLoadContext();
        var assembly = context.LoadFromStream(stream);

        var type = assembly.GetTypes().FirstOrDefault(t => typeof(Cart).IsAssignableFrom(t) && !t.IsAbstract)
            ?? throw new ArgumentException("The cart defines no public class deriving from Cart");

        // Instantiating runs the constructor — banks and tile art validate the
        // same way built-in carts do, failing loudly on bad art.
        return CartGuard.Run(() =>
        {
            var probe = (Cart)Activator.CreateInstance(type)!;

            if (string.IsNullOrWhiteSpace(probe.Id) || probe.Id.Any(c => !char.IsLetterOrDigit(c) && c != '-'))
            {
                throw new ArgumentException($"Cart Id \"{probe.Id}\" must be a lowercase-letters/digits/dash slug");
            }

            // Read once, here, where the guard counts: the console shows these and never asks the game for them again
            var (title, blurb) = (probe.Title ?? "", probe.Blurb ?? "");

            if (probe.Id.Length > MostIdLetters || title.Length is 0 or > MostTitleLetters || blurb.Length > MostBlurbLetters || $"{title}{blurb}".Any(c => c is < ' ' or > '~'))
            {
                throw new ArgumentException($"A cart's Id is at most {MostIdLetters} letters, its Title 1 to {MostTitleLetters} and its Blurb at most {MostBlurbLetters}, in plain ASCII");
            }

            return new CompiledCart
            {
                Type = type,
                Id = probe.Id.ToLowerInvariant(),
                Title = title,
                Blurb = blurb
            };
        });
    }

    private static void Refuse(IReadOnlyList<Diagnostic> diagnostics)
    {
        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8).ToList();

        if (errors.Count > 0)
        {
            throw new ArgumentException($"The cart does not compile:\n{string.Join("\n", errors)}");
        }
    }

    /// <summary>
    /// Gives a game this running copy of the app. After a hot reload several copies are in memory,
    /// and a game bound to another one derives from a Cart type this copy does not know.
    /// </summary>
    private sealed class CartLoadContext() : AssemblyLoadContext($"demake-cart-{Guid.NewGuid():N}", isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            var app = typeof(Cart).Assembly;
            return name.Name == app.GetName().Name ? app : null;
        }
    }

    private static IReadOnlyList<MetadataReference> BuildReferences()
    {
        var references = new List<MetadataReference>();
        var trusted = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? "").Split(Path.PathSeparator);
        string[] wanted = ["System.Runtime.dll", "System.Private.CoreLib.dll", "System.Collections.dll", "System.Linq.dll", "netstandard.dll"];

        foreach (var path in trusted)
        {
            if (wanted.Contains(Path.GetFileName(path)))
            {
                references.Add(MetadataReference.CreateFromFile(path));
            }
        }

        // The chip surface lives in this assembly. Under hot reload the assembly
        // can be loaded from memory (empty Location) — fall back to the build
        // output next to the entry point.
        var appAssembly = typeof(Cart).Assembly;

        if (!string.IsNullOrEmpty(appAssembly.Location))
        {
            references.Add(MetadataReference.CreateFromFile(appAssembly.Location));
        }
        else
        {
            var candidate = Path.Combine(AppContext.BaseDirectory, $"{appAssembly.GetName().Name}.dll");

            if (!File.Exists(candidate))
            {
                throw new InvalidOperationException($"Cannot locate {appAssembly.GetName().Name}.dll for cart compilation (hot-reloaded in-memory assembly) — restart the app");
            }

            references.Add(MetadataReference.CreateFromFile(candidate));
        }

        return references;
    }
}
