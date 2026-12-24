using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

internal static class GeneratorConstants
{
    public const string PipelineBehaviorAttributeName = "SecureHive.MediatR.PipelineBehaviorAttribute";

    public const string GlobalPipelineBehaviorAttributeName = "SecureHive.MediatR.GlobalPipelineBehaviorAttribute";

    public const string IgnoreGlobalPipelineBehaviorAttributeName = "SecureHive.MediatR.IgnoreGlobalPipelineBehaviorAttribute";

    public const string ServiceCollectionExtensionsName = "SecureHive.MediatR.ServiceCollectionExtensions";

    public const string GlobalRegistrationMethodName = "AddGlobalPipelineBehavior";

    public static readonly SymbolDisplayFormat FullyQualifiedTypeFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Included,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    public static readonly SymbolDisplayFormat NullableFullyQualifiedTypeFormat = FullyQualifiedTypeFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
}
