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

    public static readonly DiagnosticDescriptor InvalidGlobalBehavior = new(
        id: "SHMED002",
        title: "Global pipeline behavior cannot be applied",
        messageFormat: "Global pipeline behavior '{0}' cannot be applied: {1}",
        category: "SecureHive.MediatR",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InaccessibleRequest = new(
        id: "SHMED003",
        title: "Request is inaccessible to generated dispatch",
        messageFormat: "Request type '{0}' cannot be accessed by generated dispatch. Make the request, its response, and their containing types accessible from the assembly.",
        category: "SecureHive.MediatR",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidHandlerBehavior = new(
        id: "SHMED004",
        title: "Pipeline behavior cannot be applied to the handler",
        messageFormat: "Pipeline behavior '{0}' cannot be applied to handler '{1}': {2}",
        category: "SecureHive.MediatR",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
