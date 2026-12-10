using System.Text.Json;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Tests.Helpers;

// One place to build a snapshot, so a test reads as the shape it is asserting rather than as setup.
// Shared by every test over what a run reads out of the model.
internal sealed class ModelBuilder
{
    // The archetype a coverage's values are stored under, standing for the one the model declares.
    private const string StatedOver = "SourceCoverage";

    private readonly Dictionary<string, Guid> _ids = new(StringComparer.Ordinal);
    private readonly List<SnapshotThing> _things = new();
    private readonly List<SnapshotRelationship> _edges = new();

    internal static SnapshotThing Thing(Guid id, string? name) => new(
        id, name, false,
        new Dictionary<string, SnapshotProperty>(),
        null,
        Array.Empty<string>(),
        Array.Empty<Guid>());

    internal static SnapshotRelationship Edge(Guid subject, Guid predicate, Guid target) => new(
        Guid.NewGuid(), null, subject, predicate, target,
        new Dictionary<string, SnapshotProperty>(),
        null,
        Array.Empty<string>());

    public Guid Id(string name)
    {
        if (_ids.TryGetValue(name, out var existing)) return existing;
        var id = Guid.NewGuid();
        _ids[name] = id;
        _things.Add(Thing(id, name));
        return id;
    }

    public ModelBuilder Relate(string subject, string predicate, string target)
    {
        _edges.Add(Edge(Id(subject), Id(predicate), Id(target)));
        return this;
    }

    // The role Thing, under the identifier every model declares it by, binding the named Thing along `binds`. Held
    // by identifier rather than by name: a predicate and the role binding it can share a word.
    public ModelBuilder Bound(Role role, string name)
    {
        if (_things.All(thing => thing.Id != role.Id)) _things.Add(Thing(role.Id, role.Word));
        _edges.Add(Edge(role.Id, Id(RoleBindings.BindsPredicateName), Id(name)));
        return this;
    }

    public ModelBuilder BindingTheCoveragePredicates()
    {
        foreach (var (role, word) in CoverageWords.Bindings) Bound(role, word);
        return this;
    }

    public ModelBuilder Unbound(Role role)
    {
        _edges.RemoveAll(edge => edge.SubjectId == role.Id);
        return this;
    }

    // Re-declares a Thing as a type, carrying the flag when it is one a reader finds by mark.
    public ModelBuilder Archetype(string name, string? flag = null)
    {
        var id = Id(name);
        var properties = flag == null
            ? new Dictionary<string, SnapshotProperty>()
            : new Dictionary<string, SnapshotProperty>
            {
                [flag] = new(JsonDocument.Parse("true").RootElement, null, null),
            };

        Replace(id, name, isArchetype: true, properties);
        return this;
    }

    // A value a Thing holds in its own right, the way a registration in a template holds its address and
    // its mark. Apart from Carrying below, which builds the override shape a value written for a name the
    // archetype declares is stored in.
    public ModelBuilder Stating(string name, string property, object value)
    {
        var id = Id(name);
        var existing = _things.Single(thing => thing.Id == id);
        var properties = new Dictionary<string, SnapshotProperty>(existing.Properties)
        {
            [property] = new(JsonDocument.Parse(JsonSerializer.Serialize(value)).RootElement, null, null),
        };

        Replace(id, name, existing.IsArchetype, properties, existing.InheritedOverrides);
        return this;
    }

    // Takes a value back off, so a test over half a declaration builds the whole one and names the half it
    // is without — which reads as the case under test rather than as a list of what was left out.
    public ModelBuilder Without(string name, string property)
    {
        var id = Id(name);
        var existing = _things.Single(thing => thing.Id == id);
        var properties = new Dictionary<string, SnapshotProperty>(existing.Properties);
        properties.Remove(property);

        Replace(id, name, existing.IsArchetype, properties, existing.InheritedOverrides);
        return this;
    }

    // What a run writes onto a coverage as it goes. Every such name is one the coverage's archetype
    // declares, so the model stores the value as an override under that archetype rather than among the
    // coverage's own properties, and this builds the shape a reader actually meets.
    public ModelBuilder Carrying(string name, string property, object value)
    {
        var id = Id(name);
        var existing = _things.Single(thing => thing.Id == id);
        var stated = existing.InheritedOverrides?.GetValueOrDefault(StatedOver)?.Properties
                     ?? new Dictionary<string, SnapshotProperty>();
        var properties = new Dictionary<string, SnapshotProperty>(stated)
        {
            [property] = new(JsonDocument.Parse(JsonSerializer.Serialize(value)).RootElement, null, null),
        };

        Replace(id, name, existing.IsArchetype, existing.Properties,
            new Dictionary<string, InheritedPropertySet>
            {
                [StatedOver] = new(StatedOver, properties, null),
            });
        return this;
    }

    private void Replace(
        Guid id, string name, bool isArchetype, Dictionary<string, SnapshotProperty> properties,
        Dictionary<string, InheritedPropertySet>? overrides = null)
    {
        _things.RemoveAll(thing => thing.Id == id);
        _things.Add(new SnapshotThing(
            id, name, isArchetype, properties, overrides, Array.Empty<string>(), Array.Empty<Guid>()));
    }

    public SnapshotDocument Build() => new(0, _things, _edges);
}
