using System.Reflection;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Infrastructure.Configuration;

namespace DeskDuck.ArchitectureTests;

/// <summary>Rules for all options types, including those added later.</summary>
public sealed class OptionsTests
{
    private const string Marker = "this-must-stay-secret";

    private static readonly string[] SecretNames = ["Password", "ApiKey", "Secret", "Token"];

    public static TheoryData<Type> OptionsTypes() =>
    [
        .. new[] { typeof(IChatService).Assembly, typeof(AppPaths).Assembly }
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type.IsClass
                && !type.ContainsGenericParameters
                && type.Name.EndsWith("Options", StringComparison.Ordinal)),
    ];

    [Fact]
    public void OptionsTypes_AreFound() => Assert.True(OptionsTypes().Count >= 11);

    // LiveOptions compares values to find real changes. Classes would always count as changed.
    [Theory]
    [MemberData(nameof(OptionsTypes))]
    public void Options_AreSealedAndComparedByValue(Type type)
    {
        Assert.True(type.IsSealed);
        Assert.Equal(Activator.CreateInstance(type), Activator.CreateInstance(type));
    }

    // Records print all their properties by default. One log entry would be enough to leak a password.
    [Theory]
    [MemberData(nameof(OptionsTypes))]
    public void Options_AsText_DoNotContainSecrets(Type type)
    {
        object options = Activator.CreateInstance(type)!;
        IEnumerable<PropertyInfo> secrets = type.GetProperties().Where(property =>
            property.PropertyType == typeof(string)
            && Array.Exists(SecretNames, name => property.Name.Contains(name, StringComparison.OrdinalIgnoreCase)));

        foreach (PropertyInfo secret in secrets)
            secret.SetValue(options, Marker);

        Assert.DoesNotContain(Marker, options.ToString()!, StringComparison.Ordinal);
    }
}
