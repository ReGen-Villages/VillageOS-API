namespace vos.Service.Forage.Services;

// One call a run makes to work something out rather than to record a reading, answered with the
// provider's own body. The registration it goes through carries no reshape expression, so the fetching
// service writes nothing and hands the body back — which is what a caller needs when the answer has to be
// chosen between rather than written down.
public interface IEndpointBodyReader
{
    Task<EndpointReply> ReadAsync(
        string endpointName,
        IReadOnlyDictionary<string, string> addressParameters,
        TimeSpan? answerWithin,
        CancellationToken cancellationToken);
}

// A run must never read a provider it could not reach as a provider that answered nothing: the first is
// retried, the second is settled.
public abstract record EndpointReply
{
    public sealed record Answered(string Body) : EndpointReply;

    // The reason is written into the model, so it holds nothing of the provider's answer: that can repeat the address
    // it was asked at, which holds a key and where the site is.
    public sealed record Refused(string Reason) : EndpointReply;
}
