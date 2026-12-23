using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

internal static class HandlerDiagnosticsProvider
{
    public static IncrementalValueProvider<ImmutableArray<Diagnostic>> Collect(IncrementalGeneratorInitializationContext context)
        => context.CompilationProvider.Select(static (compilation, cancellationToken) => Collect(compilation, cancellationToken));

    private static ImmutableArray<Diagnostic> Collect(Compilation compilation, CancellationToken cancellationToken)
    {
        var handlers = SourceTypeProvider.GetConcreteTypes(compilation, cancellationToken)
            .SelectMany(static typeSymbol => RequestSymbolHelpers.GetRequestHandlerInterfaces(typeSymbol)
                .Select(handlerInterface => new HandlerRegistration(typeSymbol, handlerInterface)))
            .ToArray();

        return handlers
            .GroupBy(static handler => GetHandlerKey(handler.HandlerInterface), StringComparer.Ordinal)
            .Where(static group => group.Count() > 1)
            .Select(static group =>
            {
                var registrations = group
                    .OrderBy(static handler => handler.Implementation.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat), StringComparer.Ordinal)
                    .ToArray();

                var requestType = registrations[0].HandlerInterface.TypeArguments[0].ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat);
                var handlerTypes = string.Join(", ", registrations.Select(static handler => handler.Implementation.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat)));

                return Diagnostic.Create(
                    GeneratorDiagnostics.MultipleHandlersForRequest,
                    registrations[0].Implementation.Locations.FirstOrDefault(),
                    requestType,
                    handlerTypes);
            })
            .ToImmutableArray();
    }

    private static string GetHandlerKey(INamedTypeSymbol handlerInterface)
    {
        var requestType = handlerInterface.TypeArguments[0].ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat);
        var responseType = handlerInterface.TypeArguments.Length == 2
            ? handlerInterface.TypeArguments[1].ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat)
            : string.Empty;

        return $"{requestType}|{responseType}";
    }

    private sealed class HandlerRegistration
    {
        public HandlerRegistration(INamedTypeSymbol implementation, INamedTypeSymbol handlerInterface)
        {
            Implementation = implementation;
            HandlerInterface = handlerInterface;
        }

        public INamedTypeSymbol Implementation { get; }

        public INamedTypeSymbol HandlerInterface { get; }
    }
}
