using FluentAssertions;
using vos.PlatformClient;
using vos.StableIdentifiers;
using Xunit;

namespace vos.Hypha.Tests;

public class EachActivityRoleIsTheVersion5IdentifierOfItsWordTests
{
    // RoleIdentity.Namespace in vos.Service.Shared, which neither the client nor Hypha references.
    private static readonly Guid RoleNamespace = new("c33fcf16-6706-4f93-bfa5-8997bfaaf4bd");

    public static TheoryData<string, Guid> Roles => new()
    {
        { "signInActivity", OperatorActivityRoles.SignInActivity },
        { "signOutActivity", OperatorActivityRoles.SignOutActivity },
        { "actionActivity", OperatorActivityRoles.ActionActivity },
        { "personalDetail", vos.Hypha.Registry.PersonalDetails.Role },
        { "stateRecord", vos.Hypha.Tools.Generic.RelationshipWriteTools.StateRecordRole },
        { "range", vos.Hypha.Tools.Process.RangeDeclarations.RangeRole },
        { "judgedThing", vos.Hypha.Tools.Process.RangeDeclarations.JudgedThingRole },
        { "stateWatch", vos.Hypha.Tools.Process.RangeDeclarations.StateWatchRole },
        { "runsOn", vos.Hypha.Tools.Process.RangeDeclarations.ServiceOfAConnectionRole },
    };

    [Theory]
    [MemberData(nameof(Roles))]
    public void The_role_is_the_version_5_identifier_of_its_word(string word, Guid role) =>
        role.Should().Be(StableIdentifier.DeriveVersion5(RoleNamespace, word));
}
