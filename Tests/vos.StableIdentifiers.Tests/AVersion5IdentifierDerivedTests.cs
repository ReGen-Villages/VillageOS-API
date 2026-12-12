using Xunit;

namespace vos.StableIdentifiers.Tests;

public class AVersion5IdentifierDerivedTests
{
    private static readonly Guid DomainNameNamespace = new("6ba7b810-9dad-11d1-80b4-00c04fd430c8");
    private static readonly Guid RoleNamespace = new("c33fcf16-6706-4f93-bfa5-8997bfaaf4bd");

    [Fact]
    public void The_example_the_standard_publishes_is_derived()
    {
        Assert.Equal(
            new Guid("2ed6657d-e927-568b-95e1-2665a8aea6a2"),
            StableIdentifier.DeriveVersion5(DomainNameNamespace, "www.example.com"));
    }

    [Fact]
    public void The_identifier_of_the_role_named_role_is_the_one_every_seed_declares()
    {
        Assert.Equal(
            new Guid("7e25da68-e710-5d0d-9d6e-ca34e6a16dcb"),
            StableIdentifier.DeriveVersion5(RoleNamespace, "role"));
    }

    [Fact]
    public void The_same_name_under_the_same_namespace_gives_the_same_identifier()
    {
        Assert.Equal(
            StableIdentifier.DeriveVersion5(RoleNamespace, "Reservoir watch"),
            StableIdentifier.DeriveVersion5(RoleNamespace, "Reservoir watch"));
    }

    [Fact]
    public void Another_name_gives_another_identifier()
    {
        Assert.NotEqual(
            StableIdentifier.DeriveVersion5(RoleNamespace, "Reservoir watch"),
            StableIdentifier.DeriveVersion5(RoleNamespace, "Spring watch"));
    }

    [Fact]
    public void The_same_name_under_another_namespace_gives_another_identifier()
    {
        Assert.NotEqual(
            StableIdentifier.DeriveVersion5(RoleNamespace, "Reservoir watch"),
            StableIdentifier.DeriveVersion5(DomainNameNamespace, "Reservoir watch"));
    }

    [Fact]
    public void A_name_outside_the_basic_Latin_letters_is_hashed_as_UTF_8()
    {
        Assert.Equal(
            new Guid("ed951b05-7764-5bd0-a3c7-5f36d9acfc59"),
            StableIdentifier.DeriveVersion5(RoleNamespace, "Überlauf"));
    }
}
