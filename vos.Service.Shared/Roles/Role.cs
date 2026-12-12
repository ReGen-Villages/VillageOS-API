using vos.StableIdentifiers;

namespace vos.Service.Shared.Roles;

// A role the platform reads a model through. The word appears only in what a refusal says; the model is read
// by the identifier.
public sealed record Role(string Word, Guid Id);

// A role is a Thing the model declares, and it binds the one Thing playing it along `binds`. Its identifier is
// the standard version 5 identifier of its word under one namespace, so every seed declares the same role
// and a model may call the Thing playing it whatever suits it.
public static class RoleIdentity
{
    public static readonly Guid Namespace = new("c33fcf16-6706-4f93-bfa5-8997bfaaf4bd");

    public static Guid Of(string word) => StableIdentifier.DeriveVersion5(Namespace, word);
}
