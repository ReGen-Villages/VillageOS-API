using FluentAssertions;
using Xunit;

namespace vos.Service.Auth.Tests;

public class VosClaimsTests
{
    [Fact]
    public void ModelId_matches_the_claim_mycelium_mints()
    {
        VosClaims.ModelId.Should().Be("vos:model_id");
    }

    [Fact]
    public void TokenType_matches_the_claim_mycelium_mints()
    {
        VosClaims.TokenType.Should().Be("vos:token_type");
    }

    [Fact]
    public void The_stop_token_type_matches_the_one_mycelium_mints()
    {
        ServiceTokenTypes.Stop.Should().Be("service_stop");
    }

    [Fact]
    public void ServiceTokenType_matches_the_kind_mycelium_writes_into_a_service_token()
    {
        VosClaims.ServiceTokenType.Should().Be("service");
    }
}
