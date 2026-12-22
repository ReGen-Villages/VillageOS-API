using FluentAssertions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Intake.Tests;

// What a page holding no credential is told about the model it is submitting into. The categories are
// found by the mark their archetype carries, so a model that renamed the archetype keeps answering; the
// basemap sources are found by the archetype name every client that draws a map already reads.
public class FormOptionsReaderTests
{
    private static IEnumerable<DeclaredTerm> Terms(IEnumerable<string> names) =>
        names.Select(name => new DeclaredTerm(name, WillowBend.TermId(name)));

    [Fact]
    public void Each_category_travels_with_its_identifier_beside_its_name()
    {
        var options = FormOptionsReader.Read(DeclaredModel.Seeded().Build());

        options.AllocationCategories.Should().BeEquivalentTo(Terms(WillowBend.AllocationCategoryNames));
    }

    [Fact]
    public void A_model_that_calls_the_archetype_something_else_still_answers()
    {
        var model = new DeclaredModel()
            .WithArchetype("LandUse").Bound(LandIntakeRoles.AllocationCategory, "LandUse")
            .With("putTo").Bound(LandIntakeRoles.CategorizedAs, "putTo")
            .Relate("Orchard", "is", "LandUse")
            .WithArchetype("Parcel").Bound(LandIntakeRoles.Parcel, "Parcel").WithAreaMethods();

        var options = FormOptionsReader.Read(model.Build());

        options.AllocationCategories.Select(term => term.Name).Should().Equal("Orchard");
    }

    [Fact]
    public void A_use_laid_over_the_other_uses_is_neither_offered_nor_part_of_the_starting_split()
    {
        var model = DeclaredModel.Seeded()
            .WithArchetype("LaidOver").Bound(LandIntakeRoles.OverlayCategory, "LaidOver")
            .Relate("LaidOver", "is", "AllocationCategory")
            .Stating("turbines", (FormOptionsReader.DefaultShareProperty, 0.26), (FormOptionsReader.WordingProperty, """{"en":"Turbines"}"""))
            .Relate("turbines", "is", "LaidOver");

        var options = FormOptionsReader.Read(model.Build());

        options.AllocationCategories.Should().BeEquivalentTo(Terms(WillowBend.AllocationCategoryNames));
        options.DefaultProgramme.Sum(share => share.SharePercent).Should().Be(100);
        options.Wording.Should().NotContainKey("turbines");
        FormOptionsReader.Selector().Ids.Should().Contain(LandIntakeRoles.OverlayCategory.Id);
    }

    // A category the form offers and a submission is then refused for naming would be worse than no form,
    // and a model missing the predicate refuses every submission that names a category.
    [Fact]
    public void A_model_declaring_the_categories_but_not_the_predicate_is_refused_as_unseeded()
    {
        var model = new DeclaredModel()
            .WithArchetype("AllocationCategory").Bound(LandIntakeRoles.AllocationCategory, "AllocationCategory")
            .Relate("Orchard", "is", "AllocationCategory");

        var reading = () => FormOptionsReader.Read(model.Build());

        reading.Should().Throw<ModelNotSeededError>()
            .WithMessage("*" + LandIntakeRoles.CategorizedAs.Word + "*");
    }

    [Fact]
    public void A_basemap_source_travels_as_the_model_states_it()
    {
        var options = FormOptionsReader.Read(DeclaredModel.Seeded().Build());

        var streets = options.BasemapSources.Single(source => source.Name == WillowBend.VectorBasemapName);
        streets.StyleUrl.Should().Be(WillowBend.VectorBasemapStyleUrl);
        streets.Attribution.Should().Be(WillowBend.BasemapAttribution);
        streets.TileUrl.Should().BeNull();
    }

    [Fact]
    public void The_sources_are_read_under_the_archetype_the_basemapSource_role_binds_whatever_it_is_called()
    {
        var model = DeclaredModel.Seeded()
            .WithArchetype("Imagery").Bound(LandIntakeRoles.BasemapSource, "Imagery")
            .Without(DeclaredModel.BasemapSourceArchetype)
            .Stating("Aerial", ("attribution", "Orthophoto"), ("tileUrl", "https://tiles.example.test/{z}/{x}/{y}.png"))
            .Relate("Aerial", "is", "Imagery");

        FormOptionsReader.Read(model.Build()).BasemapSources.Select(source => source.Name).Should().Equal("Aerial");
        FormOptionsReader.Selector().Ids.Should().Contain(LandIntakeRoles.BasemapSource.Id);
        FormOptionsReader.Selector().BoundTypes.Should().Contain(LandIntakeRoles.BasemapSource.Id,
            "the sources are the members of the bound archetype, and the broker sends only what the selector asks for");
    }

    // The deepest zoom a raster pyramid has tiles for is the model's to state and the map's to fall back
    // on. Answering a figure of this service's own would be a second place the fallback lived.
    [Fact]
    public void A_raster_source_carries_the_deepest_zoom_the_model_states_and_no_figure_it_does_not()
    {
        var model = DeclaredModel.Seeded()
            .Stating("Aerial", ("attribution", "Orthophoto"), ("tileUrl", "https://tiles.example.test/{z}/{x}/{y}.png"))
            .Relate("Aerial", "is", DeclaredModel.BasemapSourceArchetype);

        var options = FormOptionsReader.Read(model.Build());

        var aerial = options.BasemapSources.Single(source => source.Name == "Aerial");
        aerial.TileUrl.Should().Be("https://tiles.example.test/{z}/{x}/{y}.png");
        aerial.MaximumZoom.Should().BeNull();
    }

    [Fact]
    public void A_source_carries_the_order_the_model_states_and_none_it_does_not()
    {
        var model = DeclaredModel.Seeded()
            .Stating("Aerial", ("attribution", "Orthophoto"), ("tileUrl", "https://tiles.example.test/{z}/{x}/{y}.png"), ("order", 2L))
            .Relate("Aerial", "is", DeclaredModel.BasemapSourceArchetype);

        var options = FormOptionsReader.Read(model.Build());

        options.BasemapSources.Single(source => source.Name == "Aerial").Order.Should().Be(2);
        options.BasemapSources.Single(source => source.Name == WillowBend.VectorBasemapName).Order.Should().BeNull();
    }

    // A deployment whose model declares no imagery draws no map, which is a form with one step less rather
    // than a service that cannot answer.
    [Fact]
    public void A_model_declaring_no_basemap_answers_with_none_rather_than_refusing()
    {
        var model = new DeclaredModel()
            .WithArchetype("AllocationCategory").Bound(LandIntakeRoles.AllocationCategory, "AllocationCategory")
            .With("categorizedAs").Bound(LandIntakeRoles.CategorizedAs, "categorizedAs")
            .Relate("Orchard", "is", "AllocationCategory")
            .WithArchetype("Parcel").Bound(LandIntakeRoles.Parcel, "Parcel").WithAreaMethods();

        var options = FormOptionsReader.Read(model.Build());

        options.BasemapSources.Should().BeEmpty();
    }

    // The parcel step records how it obtained a boundary rather than asking, so it needs to know which source
    // is which without reading a name.
    [Fact]
    public void Each_boundary_source_travels_with_the_role_that_binds_it()
    {
        var options = FormOptionsReader.Read(DeclaredModel.Seeded().Build());

        options.BoundarySources.Should().BeEquivalentTo(
        [
            new DeclaredBoundarySource(LandIntakeRoles.BoundaryDrawnByHand.Id, WillowBend.TermId("drawn-by-hand"), "drawn-by-hand"),
            new DeclaredBoundarySource(LandIntakeRoles.BoundaryImportedFromFile.Id, WillowBend.TermId("imported-from-file"), "imported-from-file"),
            new DeclaredBoundarySource(LandIntakeRoles.BoundaryFetchedFromRegister.Id, WillowBend.TermId("fetched-from-register"), "fetched-from-register"),
            new DeclaredBoundarySource(LandIntakeRoles.BoundaryGeneratedFromStatedArea.Id, WillowBend.TermId("generated-from-stated-area"), "generated-from-stated-area"),
        ]);
        FormOptionsReader.Selector().Ids.Should().Contain(LandIntakeRoles.BoundaryDrawnByHand.Id);
    }

    [Fact]
    public void A_model_binding_no_boundary_source_roles_answers_with_none()
    {
        var model = DeclaredModel.Seeded();
        foreach (var role in LandIntakeRoles.BoundarySourceRoles) model.Unbound(role);

        FormOptionsReader.Read(model.Build()).BoundarySources.Should().BeEmpty();
    }

    // The hazards a form asks about are the model's to name, so they have to reach it. A form offering a
    // word the model does not hold collects an answer the submission is then refused for.
    [Fact]
    public void Each_hazard_type_and_level_travels_with_its_identifier_beside_its_name()
    {
        var options = FormOptionsReader.Read(DeclaredModel.Seeded().Build());

        options.HazardTypes.Should().BeEquivalentTo(Terms(WillowBend.HazardTypeNames));
        options.HazardLevels.Should().BeEquivalentTo(Terms(WillowBend.HazardLevelNames));
    }

    // The same kindness the basemap gets: a deployment declaring no hazards draws one step fewer rather
    // than being unable to answer a form at all.
    [Fact]
    public void A_model_declaring_no_hazards_answers_with_none_rather_than_refusing()
    {
        var model = new DeclaredModel()
            .WithArchetype("AllocationCategory").Bound(LandIntakeRoles.AllocationCategory, "AllocationCategory")
            .With("categorizedAs").Bound(LandIntakeRoles.CategorizedAs, "categorizedAs")
            .Relate("Orchard", "is", "AllocationCategory")
            .WithArchetype("Parcel").Bound(LandIntakeRoles.Parcel, "Parcel").WithAreaMethods();

        var options = FormOptionsReader.Read(model.Build());

        options.HazardTypes.Should().BeEmpty();
        options.HazardLevels.Should().BeEmpty();
    }

    [Fact]
    public void Each_theme_travels_with_its_wording_beside_the_other_terms()
    {
        var model = DeclaredModel.Seeded()
            .WithArchetype("Theme").Bound(FormOptionsReader.ThemeRole, "Theme")
            .Stating("Water", (FormOptionsReader.WordingProperty, """{"en": "Precipitation and humidity", "de": "Niederschlag und Feuchte"}"""))
            .Relate("Water", "is", "Theme");

        var options = FormOptionsReader.Read(model.Build());

        options.Wording["Water"]["de"].Should().Be("Niederschlag und Feuchte");
    }

    // The themes a section of the report may name: found through the role binding their archetype, each with
    // what faces its tile, in the order the model gives them.
    [Fact]
    public void The_themes_travel_as_the_model_declares_them_in_the_order_it_gives_them()
    {
        var model = DeclaredModel.Seeded()
            .WithArchetype("Theme").Bound(FormOptionsReader.ThemeRole, "Theme")
            .Stating("Water", ("colour", "#3B7DE0"), ("icon", "droplet"), ("order", 2))
            .Stating("Temperature", ("colour", "#F0A840"), ("icon", "thermometer"), ("order", 1))
            .Stating("Terrain")
            .Relate("Water", "is", "Theme")
            .Relate("Temperature", "is", "Theme")
            .Relate("Terrain", "is", "Theme");

        var options = FormOptionsReader.Read(model.Build());

        options.Themes.Select(theme => theme.Name).Should().Equal("Temperature", "Water", "Terrain");
        options.Themes[0].Should().BeEquivalentTo(new DeclaredTheme(model.Id("Temperature"), "Temperature", "#F0A840", "thermometer", 1));
        options.Themes[2].Should().BeEquivalentTo(new DeclaredTheme(model.Id("Terrain"), "Terrain", null, null, null));
    }

    // An order a seed wrote as a word is no order, not a broken form: the theme keeps its place among
    // the unordered ones and everything else still answers.
    [Fact]
    public void A_theme_whose_order_is_not_a_number_is_answered_without_one()
    {
        var model = DeclaredModel.Seeded()
            .WithArchetype("Theme").Bound(FormOptionsReader.ThemeRole, "Theme")
            .Stating("Water", ("colour", "#3B7DE0"), ("order", "second"))
            .Relate("Water", "is", "Theme");

        var options = FormOptionsReader.Read(model.Build());

        options.Themes.Single().Should().BeEquivalentTo(new DeclaredTheme(model.Id("Water"), "Water", "#3B7DE0", null, null));
    }

    // A model seeded before the tile design declares no themes, and its report draws as a list rather
    // than the form refusing to answer.
    [Fact]
    public void A_model_declaring_no_themes_answers_with_none_rather_than_refusing()
    {
        var options = FormOptionsReader.Read(DeclaredModel.Seeded().Build());

        options.Themes.Should().BeEmpty();
    }

    [Fact]
    public void A_model_binding_two_theme_archetypes_is_refused_as_unseeded()
    {
        var model = DeclaredModel.Seeded()
            .WithArchetype("Theme").Bound(FormOptionsReader.ThemeRole, "Theme")
            .WithArchetype("Motif").Bound(FormOptionsReader.ThemeRole, "Motif");

        var reading = () => FormOptionsReader.Read(model.Build());

        reading.Should().Throw<ModelNotSeededError>().WithMessage("*Theme*Motif*");
    }

    [Fact]
    public void Each_layer_kind_travels_with_its_colour_and_its_wording()
    {
        var model = DeclaredModel.Seeded()
            .WithArchetype("SiteLayerKind").Bound(LandIntakeRoles.SiteLayerKind, "SiteLayerKind")
            .Stating("flood-extent", ("colour", "#56CCF2"), (FormOptionsReader.WordingProperty, """{"en": "Flood extent", "de": "Überflutungsfläche"}"""))
            .Stating("other-layer")
            .Relate("flood-extent", "is", "SiteLayerKind")
            .Relate("other-layer", "is", "SiteLayerKind");

        var options = FormOptionsReader.Read(model.Build());

        options.LayerKinds.Should().BeEquivalentTo(
        [
            new DeclaredLayerKind(WillowBend.TermId("flood-extent"), "flood-extent", "#56CCF2", []),
            new DeclaredLayerKind(WillowBend.TermId("other-layer"), "other-layer", null, []),
        ]);
        options.Wording["flood-extent"]["de"].Should().Be("Überflutungsfläche");
        FormOptionsReader.Selector().Ids.Should().Contain(LandIntakeRoles.SiteLayerKind.Id);
        FormOptionsReader.Selector().BoundTypes.Should().Contain(LandIntakeRoles.SiteLayerKind.Id,
            "the kinds are the members of the bound archetype, and the broker sends only what the selector asks for");
    }

    [Fact]
    public void Each_layer_kind_travels_with_the_themes_it_is_shown_under_in_the_order_the_form_offers_them()
    {
        var options = FormOptionsReader.Read(LayerKindsUnderThemes().Build());

        options.LayerKinds.Should().BeEquivalentTo(
        [
            new DeclaredLayerKind(WillowBend.TermId("brook-or-wadi"), "brook-or-wadi", null, ["Vegetation", "Water"]),
            new DeclaredLayerKind(WillowBend.TermId("flood-extent"), "flood-extent", null, ["Water"]),
            new DeclaredLayerKind(WillowBend.TermId("other-layer"), "other-layer", null, []),
        ], strictly => strictly.WithStrictOrdering());
        FormOptionsReader.Selector().Ids.Should().Contain(LandIntakeRoles.ShownUnder.Id,
            "the predicate is known only through the role that binds it");
    }

    [Fact]
    public void A_model_binding_no_shown_under_role_answers_every_layer_kind_with_no_themes()
    {
        var options = FormOptionsReader.Read(LayerKindsUnderThemes().Unbound(LandIntakeRoles.ShownUnder).Build());

        options.LayerKinds.Should().OnlyContain(kind => kind.Themes.Count == 0);
        options.LayerKinds.Should().HaveCount(3);
    }

    [Fact]
    public void A_kind_shown_under_a_thing_that_is_not_one_of_the_form_s_themes_is_answered_without_it()
    {
        var model = LayerKindsUnderThemes().Relate("other-layer", "shownUnder", "Basemap");

        var options = FormOptionsReader.Read(model.Build());

        options.LayerKinds.Single(kind => kind.Name == "other-layer").Themes.Should().BeEmpty();
    }

    private static DeclaredModel LayerKindsUnderThemes() => DeclaredModel.Seeded()
        .WithArchetype("Theme").Bound(FormOptionsReader.ThemeRole, "Theme")
        .Stating("Vegetation", ("order", 1))
        .Stating("Water", ("order", 2))
        .Relate("Vegetation", "is", "Theme")
        .Relate("Water", "is", "Theme")
        .WithArchetype("SiteLayerKind").Bound(LandIntakeRoles.SiteLayerKind, "SiteLayerKind")
        .With("shownUnder").Bound(LandIntakeRoles.ShownUnder, "shownUnder")
        .Relate("brook-or-wadi", "is", "SiteLayerKind")
        .Relate("flood-extent", "is", "SiteLayerKind")
        .Relate("other-layer", "is", "SiteLayerKind")
        .Relate("brook-or-wadi", "shownUnder", "Water")
        .Relate("brook-or-wadi", "shownUnder", "Vegetation")
        .Relate("flood-extent", "shownUnder", "Water");

    [Fact]
    public void A_model_declaring_no_site_layer_offers_no_layer_kinds()
    {
        FormOptionsReader.Read(DeclaredModel.Seeded().Build()).LayerKinds.Should().BeEmpty();
    }

    [Fact]
    public void An_unseeded_model_is_refused_rather_than_answered_empty()
    {
        var reading = () => FormOptionsReader.Read(new DeclaredModel().Build());

        reading.Should().Throw<ModelNotSeededError>();
    }

    // A term is submitted by its name, and shown in words a reader understands: its wording in each language
    // travels beside the lists, under the name the list offers.
    [Fact]
    public void A_terms_wording_travels_under_its_name()
    {
        var hazardType = WillowBend.HazardTypeNames[0];
        var level = WillowBend.HazardLevelNames[0];
        var category = WillowBend.AllocationCategoryNames[0];
        var model = DeclaredModel.Seeded()
            .Stating(hazardType, (FormOptionsReader.WordingProperty, """{"en": "River flood", "de": "Flusshochwasser"}"""))
            .Stating(level, (FormOptionsReader.WordingProperty, """{"en": "High", "ar": "مرتفع"}"""))
            .Stating(category, (FormOptionsReader.WordingProperty, """{"en": "Housing"}"""));

        var options = FormOptionsReader.Read(model.Build());

        options.Wording[hazardType].Should().Equal(new Dictionary<string, string> { ["en"] = "River flood", ["de"] = "Flusshochwasser" });
        options.Wording[level]["ar"].Should().Be("مرتفع");
        options.Wording[category]["en"].Should().Be("Housing");
    }

    [Fact]
    public void A_term_stating_no_wording_is_left_to_its_name()
    {
        var options = FormOptionsReader.Read(DeclaredModel.Seeded().Build());

        options.Wording.Should().BeEmpty();
    }

    // Wording is shown, never resolved against, so wording that cannot be read costs a reader the words and
    // nothing else — the form still answers, and the term is shown by its name.
    [Theory]
    [InlineData("River flood")]
    [InlineData("""["River flood"]""")]
    [InlineData("""{"en": 3}""")]
    public void Wording_that_is_not_words_by_language_is_left_out_rather_than_refusing_the_form(string stated)
    {
        var hazardType = WillowBend.HazardTypeNames[0];
        var model = DeclaredModel.Seeded().Stating(hazardType, (FormOptionsReader.WordingProperty, stated));

        var options = FormOptionsReader.Read(model.Build());

        options.Wording.Should().NotContainKey(hazardType);
    }

    private const string RegisterTerms = "Register terms";

    private static DeclaredModel WithRegisterTerms() => DeclaredModel.Seeded()
        .With("needs").Bound(PlatformRoles.Licence, "needs")
        .Stating(RegisterTerms,
            (FormOptionsReader.WordingProperty, """{"en": "Register terms", "nl": "Registervoorwaarden"}"""),
            (FormOptionsReader.CreditLineProperty, "© The parcel register"),
            (FormOptionsReader.TermsAddressProperty, "https://register.example/terms"),
            (FormOptionsReader.CommercialUseAllowedProperty, false),
            (FormOptionsReader.CreditRequiredProperty, true))
        .Relate(WillowBend.ParcelRegisterName, "needs", RegisterTerms);

    // A page holds no credential to read the model, so the credits it shows for the lookups it called come from here.
    [Fact]
    public void Each_lookup_travels_with_the_role_that_binds_it_and_the_fields_of_each_licence_it_needs()
    {
        var model = WithRegisterTerms();

        var options = FormOptionsReader.Read(model.Build());

        options.Lookups.Should().BeEquivalentTo(
        [
            new DeclaredLookupLicences(PositionLookupReader.ParcelLookupRole.Id, model.Id(WillowBend.ParcelRegisterName),
                WillowBend.ParcelRegisterName,
                [
                    new DeclaredLicence(model.Id(RegisterTerms), RegisterTerms,
                        new Dictionary<string, string> { ["en"] = "Register terms", ["nl"] = "Registervoorwaarden" },
                        "© The parcel register", "https://register.example/terms", false, true),
                ]),
            new DeclaredLookupLicences(PositionLookupReader.PlaceSearchRole.Id, model.Id(WillowBend.PlaceSearchName),
                WillowBend.PlaceSearchName, []),
        ]);
        FormOptionsReader.Selector().Ids.Should().Contain(PlatformRoles.Licence.Id);
        FormOptionsReader.Selector().Traverse.Should().ContainEquivalentOf(
            new TraverseRule { PredicateRole = PlatformRoles.Licence.Id, Direction = "outgoing", Depth = 1 });
    }

    [Fact]
    public void A_licence_stating_none_of_its_fields_travels_with_its_name_alone()
    {
        var model = DeclaredModel.Seeded()
            .With("needs").Bound(PlatformRoles.Licence, "needs")
            .With(RegisterTerms)
            .Relate(WillowBend.ParcelRegisterName, "needs", RegisterTerms);

        var licence = FormOptionsReader.Read(model.Build()).Lookups
            .Single(lookup => lookup.Role == PositionLookupReader.ParcelLookupRole.Id).Licences.Single();

        licence.Should().Be(new DeclaredLicence(model.Id(RegisterTerms), RegisterTerms, null, null, null, null, null));
    }

    [Fact]
    public void A_model_binding_no_licence_role_answers_each_lookup_with_no_licences()
    {
        var model = WithRegisterTerms().Unbound(PlatformRoles.Licence);

        FormOptionsReader.Read(model.Build()).Lookups.Should().AllSatisfy(lookup => lookup.Licences.Should().BeEmpty());
    }

    private static DeclaredModel WithStudiedSitesLimit(object mostSites) => DeclaredModel.Seeded()
        .Stating("SitesOfOneFileStudiedTogether", (FormOptionsReader.MostSitesProperty, mostSites))
        .Bound(LandIntakeRoles.SitesStudiedTogether, "SitesOfOneFileStudiedTogether");

    [Fact]
    public void The_form_answers_the_most_sites_of_one_file_the_model_lets_a_person_study_together()
    {
        FormOptionsReader.Read(WithStudiedSitesLimit(10L).Build()).MostSitesStudiedTogether.Should().Be(10);
        FormOptionsReader.Selector().Ids.Should().Contain(LandIntakeRoles.SitesStudiedTogether.Id);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-3L)]
    public void A_limit_under_one_site_answers_one_site(long mostSites)
    {
        FormOptionsReader.Read(WithStudiedSitesLimit(mostSites).Build()).MostSitesStudiedTogether.Should().Be(1);
    }

    [Fact]
    public void A_model_stating_no_limit_answers_one_site()
    {
        FormOptionsReader.Read(DeclaredModel.Seeded().Build()).MostSitesStudiedTogether.Should().Be(1);
    }

    private static DeclaredModel WithEditPause(object milliseconds) => DeclaredModel.Seeded()
        .Stating("PauseBeforeAPublicPagePosts", (FormOptionsReader.PauseMillisecondsProperty, milliseconds))
        .Bound(LandIntakeRoles.PublicPagePostPause, "PauseBeforeAPublicPagePosts");

    [Fact]
    public void The_form_answers_the_pause_the_model_states_before_a_page_sends_an_edit()
    {
        FormOptionsReader.Read(WithEditPause(1000L).Build()).EditPauseMilliseconds.Should().Be(1000);
        FormOptionsReader.Selector().Ids.Should().Contain(LandIntakeRoles.PublicPagePostPause.Id);
    }

    [Fact]
    public void A_pause_below_zero_answers_no_pause()
    {
        FormOptionsReader.Read(WithEditPause(-5L).Build()).EditPauseMilliseconds.Should().Be(0);
    }

    [Fact]
    public void A_model_stating_no_pause_answers_no_pause()
    {
        FormOptionsReader.Read(DeclaredModel.Seeded().Build()).EditPauseMilliseconds.Should().Be(0);
    }
}
