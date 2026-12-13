namespace vos.Service.Auth;

// Claim names read off a Mycelium-signed token. Mycelium mints the claim, so a spelling that
// differs from the platform's own copy authenticates nothing, and fails only at run time.
public static class VosClaims
{
    public const string ModelId = "vos:model_id";

    // Which kind of credential the token is: a person's sign-in, a service's, a stream's, an API key's.
    public const string TokenType = "vos:token_type";

    public const string ServiceTokenType = "service";

    // Which of a person's chat applications a token was issued to, as the person allowed it in.
    public const string Connection = "vos:connection";
}
