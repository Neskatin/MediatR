using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

internal static class GeneratorDiagnostics
{
    public static readonly DiagnosticDescriptor MultipleHandlersForRequest = new(
        id: "SHMED001",
        title: "Multiple request handlers found",
        messageFormat: "Multiple handlers were found for request type '{0}': {1}",
        category: "SecureHive.MediatR",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);
}
