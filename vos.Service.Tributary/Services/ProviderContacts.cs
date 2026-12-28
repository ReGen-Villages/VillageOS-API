namespace vos.Service.Tributary.Services;

// A setting rather than a value of the registration, because a contact can be a person's address and the model keeps its history.
public sealed class ProviderContacts(IReadOnlyDictionary<string, string> contactByHost)
{
    public const string ConfigurationSection = "ProviderContacts";
    public const string ClientName = "ProviderWithAContact";

    public static ProviderContacts FromConfiguration(IConfiguration configuration) =>
        new(configuration.GetSection(ConfigurationSection).GetChildren()
            .Select(entry => (Host: entry["Host"], Contact: entry["Contact"]))
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Host) && !string.IsNullOrWhiteSpace(entry.Contact))
            .ToDictionary(entry => entry.Host!, entry => entry.Contact!, StringComparer.OrdinalIgnoreCase));

    // A followed redirect would send the contact on to another host.
    public static void AddClientTo(IServiceCollection services) =>
        services.AddHttpClient(ClientName).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

    public string? For(Uri address) => contactByHost.GetValueOrDefault(address.Host);

    public string ClientNameFor(Uri address) => For(address) is null ? string.Empty : ClientName;
}
