using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Intake.Tests;

public class AssistedPageWordsTests
{
    [Fact]
    public void The_page_has_every_language_the_public_pages_have()
    {
        var publicPages = Directory.GetFiles(
                Path.Combine(RepositoryRoot.Find(), "vos.Trellis", "src", "i18n", "locales"), "??.ts")
            .Select(Path.GetFileNameWithoutExtension);

        AssistedPageWords.EveryLanguage.Select(words => words.Language).Should().BeEquivalentTo(publicPages);
    }

    [Fact]
    public void Every_language_has_its_own_words_for_everything_the_page_says()
    {
        foreach (var said in typeof(AssistedPageWords).GetProperties().Where(property => property.PropertyType == typeof(string)))
            AssistedPageWords.EveryLanguage.Select(words => (string)said.GetValue(words)!)
                .Should().OnlyHaveUniqueItems(said.Name).And.NotContain(string.Empty);
    }

    [Fact]
    public void Every_language_states_the_address_and_each_limit()
    {
        AssistedPageWords.EveryLanguage
            .SelectMany(words => (string[])[words.CodeSentTo, words.FileTooLarge, words.TickOneToMost, words.TooManyCorners])
            .Should().OnlyContain(sentence => sentence.Contains("{0}"));
    }
}
