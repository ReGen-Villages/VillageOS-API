namespace vos.Pages;

// Address is the segment the console addresses the page by. Readable is false where the page's
// description could not be read; the page is still listed, with its name as its title.
public sealed record PageListing(string Id, string Name, string Title, string Address, bool Readable);

public sealed record PageToDraw(IReadOnlyList<string> Readings, IReadOnlySet<string> ThingsUsed);

// A page that holds an action list or a form. Choices are the ones written on the page: one drawn from the model takes a read of its own.
public sealed record PageTakingPresses(string Id, string Title, IReadOnlyList<string> WaitingStates, IReadOnlyList<string> Choices);

public sealed record PageScope(string Id, string Name);
