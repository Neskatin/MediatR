namespace SecureHive.MediatR.SourceGenerators;

internal sealed record RequestType
{
    public RequestType(
        string typeParameters,
        string constraints,
        string accessibility,
        string fullTypeName,
        string? responseType)
    {
        TypeParameters = typeParameters;
        Constraints = constraints;
        Accessibility = accessibility;
        FullTypeName = fullTypeName;
        ResponseType = responseType;
    }

    public string TypeParameters { get; }

    public string Constraints { get; }

    public string Accessibility { get; }

    public string FullTypeName { get; }

    public string? ResponseType { get; }
}
