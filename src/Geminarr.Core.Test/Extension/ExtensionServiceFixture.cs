using Geminarr.Core.Connection;
using Geminarr.Core.Extension;
using Geminarr.Core.Pipeline;
using Geminarr.Core.Test.Access;
using Geminarr.Core.Test.Support;
using Microsoft.Extensions.Time.Testing;

namespace Geminarr.Core.Test.Extension;

public sealed class ExtensionServiceFixture : IDisposable
{
    private readonly TestDatabase _workspace = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 18, 9, 0, 0, TimeSpan.Zero));
    private readonly ExtensionInbox _inbox;
    private readonly PassTrigger _trigger = new();
    private readonly ConversationStore _conversations;
    private readonly OutboxStore _outbox;
    private readonly ConnectionTracker _connection;

    public ExtensionServiceFixture()
    {
        _conversations = new ConversationStore(_workspace.Database);
        _outbox = new OutboxStore(_workspace.Database);
        _connection = Tracking.Of(new ConnectionStore(_workspace.Database, _clock), Options.Of(new ReaderOptions()), _clock);
        _inbox = new ExtensionInbox(() => _connection.Current().State == ConnectionState.Paused);
    }

    public void Dispose()
    {
        _trigger.Dispose();
        _workspace.Dispose();
    }

    private ExtensionService Subject(ReaderKind kind = ReaderKind.Web, int maxOpen = 5, int maxListed = 40, int roundMinutes = 15, int backfill = 10, int historyMinutes = 1, int? testSeconds = null) =>
        new(_inbox, _conversations, _outbox, _trigger, Options.Of(new ReaderOptions { Kind = kind, MaxOpenPerPass = maxOpen, MaxListed = maxListed, BackfillPerPass = backfill }), Options.Of(new ExtensionOptions { RoundMinutes = roundMinutes, HistoryRoundMinutes = historyMinutes, TestRoundSeconds = testSeconds }), _clock);

    private static PushedItem Item(string? id, string? title = "T") => new(id, title);

    /// <summary>Geminarr asks for a conversation by answering a list that holds it: only then does it take it.</summary>
    private void AskFor(params string[] ids) => Subject().Handle(ListOf([.. ids.Select(id => Item(id))]));

    private static ExtensionPushRequest ListOf(params PushedItem[] items) => new("list", null, null, null, items, null, "1.0.0");

    private static ExtensionPushRequest ConversationOf(string? id, params PushedTurn[] turns) => new("conversation", null, id, "A title", null, turns, "1.0.0");

    [Theory]
    [InlineData(ReaderKind.None)]
    [InlineData(ReaderKind.Demo)]
    public void should_refuse_everything_when_the_reader_is_not_the_web_one(ReaderKind kind)
    {
        var result = Subject(kind).Handle(new ExtensionPushRequest("state", true, null, null, null, null, null));

        result.Accepted.Should().BeFalse();
        result.Problem.Should().Contain("GEMINARR__READER__KIND");
        _inbox.Session.Should().BeNull();
    }

    [Fact]
    public void should_refuse_a_kind_that_it_does_not_know_and_a_state_that_says_nothing()
    {
        Subject().Handle(new ExtensionPushRequest("something", null, null, null, null, null, null)).Accepted.Should().BeFalse();
        Subject().Handle(new ExtensionPushRequest(null, null, null, null, null, null, null)).Accepted.Should().BeFalse();
        Subject().Handle(new ExtensionPushRequest("state", null, null, null, null, null, null)).Accepted.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, "1.2.3", "1.2.3")]
    [InlineData(false, "1.0.0-rc.1+a", "1.0.0-rc.1+a")]
    [InlineData(true, "a version that is a sentence", null)]
    [InlineData(true, "", null)]
    public void should_record_the_state_with_a_version_that_is_a_version_and_nothing_else(bool signedIn, string version, string? kept)
    {
        var result = Subject().Handle(new ExtensionPushRequest("state", signedIn, null, null, null, null, version));

        result.Accepted.Should().BeTrue();
        _inbox.Session.Should().Be(new ExtensionSession(signedIn, kept, _clock.GetUtcNow()));
    }

    private static ExtensionPushRequest ListOfMany(int count, bool? complete = null) =>
        new("list", null, null, null, [.. Enumerable.Range(0, count).Select(index => Item($"c{index}"))], null, "1.0.0", Complete: complete);

    [Fact]
    public void should_ask_for_a_few_older_conversations_besides_the_recent_ones_that_changed()
    {
        // Three are looked at by a pass (two opened), the rest of the list is the history: four of it at a time, from the newest.
        var result = Subject(maxOpen: 2, maxListed: 3, backfill: 4).Handle(ListOfMany(12));

        result.Open.Should().Equal("c0", "c1", "c3", "c4", "c5", "c6");
    }

    [Fact]
    public void should_ask_for_the_next_older_ones_once_the_first_were_read_and_nothing_when_all_are_known()
    {
        var subject = Subject(maxOpen: 1, maxListed: 2, backfill: 3);
        subject.Handle(ListOfMany(7)).Open.Should().Equal("c0", "c2", "c3", "c4");
        foreach (var id in new[] { "c0", "c2", "c3", "c4" })
        {
            subject.Handle(ConversationOf(id, new PushedTurn("user", "hi"))).Accepted.Should().BeTrue();
            var turns = _inbox.Take(id)!.Turns;
            _conversations.Save(new ConversationRecord(id, null, _clock.GetUtcNow(), _clock.GetUtcNow(), _clock.GetUtcNow(), id == "c0" ? 0 : int.Parse(id[1..]), turns.Count, turns.Count, null, 0, "web", ConversationStates.Synced, null));
        }

        Subject(maxOpen: 1, maxListed: 2, backfill: 3).Handle(ListOfMany(7)).Open.Should().Equal("c0", "c5", "c6");
    }

    private static PushedTurn[] Said(params string[] texts) => [.. texts.Select((text, index) => new PushedTurn(index % 2 == 0 ? "user" : "assistant", text))];

    private static ExtensionPushRequest EndOf(string id, params PushedTurn[] turns) => new("conversation", null, id, "A title", null, turns, "1.0.0", Complete: false);

    /// <summary>A conversation that Geminarr holds whole: these turns were read and sent, and its anchor is that of the last three.</summary>
    private void Holds(string id, int sentOf, params string[] texts)
    {
        var turns = texts.Select((text, index) => new Turn(index % 2 == 0 ? "user" : "assistant", null, text)).ToList();
        _conversations.Save(new ConversationRecord(id, null, _clock.GetUtcNow(), _clock.GetUtcNow(), _clock.GetUtcNow(), 0, turns.Count, sentOf, ConversationLines.HashOf(turns[^1]), 0, "web", ConversationStates.Synced, null, ConversationLines.AnchorOf(turns.TakeLast(ConversationLines.AnchorTurns))));
    }

    [Fact]
    public void should_say_which_of_the_conversations_it_asks_for_can_be_read_from_their_end()
    {
        Holds("whole", 5, "a", "b", "c", "d", "e");
        Holds("unsent", 3, "a", "b", "c", "d", "e");
        _conversations.Save(new ConversationRecord("noanchor", null, _clock.GetUtcNow(), _clock.GetUtcNow(), _clock.GetUtcNow(), 1, 2, 2, null, 0, "web", ConversationStates.Synced, null));

        var result = Subject().Handle(ListOf(Item("whole"), Item("unsent"), Item("noanchor"), Item("never-seen")));

        result.Open.Should().Equal("whole", "unsent", "noanchor", "never-seen");
        result.Anchored.Should().Equal("whole");
    }

    [Fact]
    public void should_take_the_end_of_a_conversation_that_joins_what_was_sent_and_know_where_it_begins()
    {
        Holds("c1", 5, "a", "b", "c", "d", "e");
        AskFor("c1");

        var result = Subject().Handle(EndOf("c1", Said("c", "d", "e", "f", "g")));

        result.Should().Match<ExtensionPushResult>(answer => answer.Accepted && !answer.More);
        var content = _inbox.Take("c1")!;
        (content.First, content.Turns.Count).Should().Be((2, 5), "the first of the three turns that were sent is the third turn of the conversation");
    }

    [Fact]
    public void should_take_an_end_that_holds_a_secret_as_joining_what_was_sent_with_the_secret_masked()
    {
        // What was sent was masked by the service and again by the pass: the end, masked once by the service, still finds its anchor.
        var secret = "my token is ghp_" + new string('a', 36);
        var masked = Geminarr.Core.Masking.SecretMasker.Mask(Geminarr.Core.Masking.SecretMasker.Mask(secret));
        Holds("c1", 5, "a", "b", "c", masked, "e");
        AskFor("c1");

        var result = Subject().Handle(EndOf("c1", Said("c", secret, "e", "f")));

        result.More.Should().BeFalse();
        _inbox.Take("c1")!.First.Should().Be(2);
    }

    private static ExtensionPushRequest Unfinished(string id) => new("unfinished", null, id, null, null, null, "1.0.0");

    [Fact]
    public void should_mark_a_conversation_that_could_not_be_read_to_its_beginning_and_not_ask_for_it_again_for_some_hours()
    {
        AskFor("c0");

        Subject().Handle(Unfinished("c0")).Accepted.Should().BeTrue();

        var record = _conversations.Get("c0")!;
        (record.State, record.LastError).Should().Be((ConversationStates.Error, ExtensionService.UnfinishedReason));
        Subject().Handle(ListOf(Item("c0"), Item("c1"))).Open.Should().Equal("c1");
        _clock.Advance(ExtensionInbox.UnfinishedFor + TimeSpan.FromMinutes(1));
        Subject().Handle(ListOf(Item("c0"), Item("c1"))).Open.Should().Equal("c0", "c1");
    }

    [Fact]
    public void should_keep_what_it_holds_of_a_conversation_that_could_not_be_read_whole_again_and_say_only_that_it_is_in_error()
    {
        Holds("c0", 5, "a", "b", "c", "d", "e");
        AskFor("c0");

        Subject().Handle(Unfinished("c0"));

        var record = _conversations.Get("c0")!;
        (record.TurnsKnown, record.TurnsSent, record.State).Should().Be((5, 5, ConversationStates.Error));
    }

    [Fact]
    public void should_refuse_that_a_conversation_it_did_not_ask_for_could_not_be_read()
    {
        Subject().Handle(Unfinished("c0")).Accepted.Should().BeFalse();
        _conversations.Get("c0").Should().BeNull();
    }

    [Fact]
    public void should_forget_that_a_conversation_could_not_be_read_once_it_has_been_read()
    {
        _inbox.RecordUnfinished("c0", _clock.GetUtcNow());
        _inbox.IsUnfinished("c0", _clock.GetUtcNow()).Should().BeTrue();

        _inbox.RecordConversation("c0", "T", [new Turn("user", null, "hi")], _clock.GetUtcNow());

        _inbox.IsUnfinished("c0", _clock.GetUtcNow()).Should().BeFalse();
    }

    [Fact]
    public void should_ask_for_the_whole_conversation_when_the_end_does_not_join_what_was_sent()
    {
        Holds("c1", 5, "a", "b", "c", "d", "e");
        AskFor("c1");

        // The last answer was regenerated: the three last turns that were sent are no longer there.
        var result = Subject().Handle(EndOf("c1", Said("c", "d", "E (again)", "f", "g")));

        result.Should().Match<ExtensionPushResult>(answer => answer.Accepted && answer.More);
        _inbox.Has("c1").Should().BeFalse("nothing of a part that does not join is held");
    }

    [Theory]
    [InlineData("never-seen")]
    [InlineData("unsent")]
    public void should_ask_for_the_whole_conversation_when_it_is_not_one_that_can_be_read_from_its_end(string id)
    {
        Holds("unsent", 3, "a", "b", "c", "d", "e");
        AskFor(id);

        Subject().Handle(EndOf(id, Said("c", "d", "e"))).More.Should().BeTrue();
    }

    [Fact]
    public void should_hold_the_whole_of_a_conversation_that_says_it_is_complete_or_does_not_say()
    {
        Holds("c1", 5, "a", "b", "c", "d", "e");
        AskFor("c1");

        Subject().Handle(ConversationOf("c1", Said("a", "b", "c", "d", "e", "f"))).More.Should().BeFalse();

        var content = _inbox.Take("c1")!;
        (content.First, content.Turns.Count).Should().Be((0, 6));
    }

    [Fact]
    public void should_ask_for_no_more_than_the_extension_opens_the_recent_ones_first()
    {
        var result = Subject(maxOpen: 30, maxListed: 40, backfill: 20).Handle(ListOfMany(100));

        result.Open.Should().HaveCount(ExtensionService.MaxOpenPerAnswer);
        result.Open.Take(30).Should().Equal(Enumerable.Range(0, ExtensionService.MaxOpenPerAnswer).Select(index => $"c{index}"), "the recent ones come first, and the backfill takes what is left");
    }

    [Fact]
    public void should_forget_that_a_list_ended_when_the_operator_disconnects()
    {
        Subject().Handle(ListOfMany(2, complete: true));
        _inbox.ListWithEnd().Complete.Should().BeTrue();

        _inbox.RequestSignOut();

        _inbox.ListWithEnd().Should().Be(((IReadOnlyList<ConversationHeader>)[], false));
    }

    [Fact]
    public void should_not_ask_again_for_a_conversation_that_was_handed_over_and_waits_for_the_pass()
    {
        var subject = Subject(maxOpen: 1, maxListed: 2, backfill: 3);
        subject.Handle(ListOfMany(7)).Open.Should().Equal("c0", "c2", "c3", "c4");
        subject.Handle(ConversationOf("c3", new PushedTurn("user", "hi"))).Accepted.Should().BeTrue();

        subject.Handle(ListOfMany(7)).Open.Should().Equal("c0", "c2", "c4", "c5");
    }

    [Fact]
    public void should_ask_for_no_older_conversation_when_the_history_is_switched_off()
    {
        Subject(maxOpen: 2, maxListed: 3, backfill: 0).Handle(ListOfMany(12)).Open.Should().Equal("c0", "c1");
    }

    [Fact]
    public void should_ask_for_no_older_conversation_while_the_operator_is_disconnected()
    {
        _inbox.RequestSignOut();

        Subject(maxOpen: 2, maxListed: 3, backfill: 4).Handle(ListOfMany(12)).Open.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public void should_keep_whether_the_page_said_that_its_list_ends_there(bool? said, bool kept)
    {
        Subject().Handle(ListOfMany(2, said));

        _inbox.ListComplete.Should().Be(kept);
    }

    [Fact]
    public async Task should_ask_for_a_pass_when_the_page_says_that_nobody_is_signed_in_and_not_when_it_says_the_same_again()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, null));
        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeTrue("the first word is a change");

        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, null));
        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeFalse("the same word again changes nothing");

        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, null));
        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    [Fact]
    public async Task should_ask_for_a_pass_when_a_list_comes_after_a_page_that_nobody_was_signed_in_to_and_not_otherwise()
    {
        var subject = Subject();
        subject.Handle(ListOf(Item("a")));
        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeFalse("a list brings no news until a conversation comes with it");

        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, null));
        await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken);
        subject.Handle(ListOf(Item("a")));

        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeTrue("somebody signed in again");
    }

    [Fact]
    public void should_ask_for_the_conversations_that_are_new_and_not_for_the_ones_that_it_has()
    {
        _inbox.RecordConversation("have", "T", [new Turn("user", null, "x")], _clock.GetUtcNow());

        var result = Subject().Handle(ListOf(Item("have"), Item("new1"), Item("new2")));

        result.Accepted.Should().BeTrue();
        result.Open.Should().Equal("new1", "new2");
        _inbox.List().Select(header => (header.Id, header.Rank)).Should().Equal(("have", 0), ("new1", 1), ("new2", 2));
        _inbox.Session!.SignedIn.Should().BeTrue("a list is the page of an account");
    }

    [Fact]
    public void should_ask_for_no_more_than_a_pass_opens_and_the_most_recent_first()
    {
        var result = Subject(maxOpen: 2).Handle(ListOf(Item("a"), Item("b"), Item("c")));

        result.Open.Should().Equal("a", "b");
    }

    [Fact]
    public void should_not_ask_again_for_a_conversation_that_has_not_changed()
    {
        _conversations.Save(new ConversationRecord("old", ConversationLines.TitleHashOf("T"), _clock.GetUtcNow(), _clock.GetUtcNow(), _clock.GetUtcNow(), 3, 2, 2, null, 0, "web", ConversationStates.Synced, null));

        var result = Subject().Handle(ListOf(Item("x0"), Item("x1"), Item("x2"), Item("old")));

        result.Open.Should().Equal("x0", "x1", "x2");
    }

    [Fact]
    public void should_forget_a_duplicate_in_a_list_and_keep_the_first_place()
    {
        Subject().Handle(ListOf(Item("a"), Item("b"), Item("a")));

        _inbox.List().Select(header => header.Id).Should().Equal("a", "b");
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("a/../b")]
    public void should_refuse_a_list_with_an_id_that_is_not_one(string? id)
    {
        Subject().Handle(ListOf(Item("fine"), Item(id))).Accepted.Should().BeFalse();
        _inbox.List().Should().BeEmpty("nothing of a refused list is kept");
    }

    [Fact]
    public void should_refuse_a_list_that_is_missing_or_too_long()
    {
        Subject().Handle(new ExtensionPushRequest("list", null, null, null, null, null, null)).Accepted.Should().BeFalse();
        Subject().Handle(ListOf([.. Enumerable.Range(0, ExtensionService.MaxPushedItems + 1).Select(i => Item($"c{i}"))])).Accepted.Should().BeFalse();
    }

    [Fact]
    public void should_cut_a_title_that_is_too_long()
    {
        Subject().Handle(ListOf(Item("a", new string('t', ExtensionService.MaxTitleLength + 50))));

        _inbox.List().Single().Title!.Length.Should().Be(ExtensionService.MaxTitleLength);
    }

    [Fact]
    public async Task should_take_a_conversation_and_ask_for_a_pass_at_once()
    {
        AskFor("c1");
        var result = Subject().Handle(ConversationOf("c1", new PushedTurn("user", "hi"), new PushedTurn("assistant", "hello")));

        result.Accepted.Should().BeTrue();
        _inbox.Take("c1")!.Turns.Select(turn => (turn.Role, turn.Text)).Should().Equal(("user", "hi"), ("assistant", "hello"));
        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeTrue("the pass runs now and does not wait for its hour");
    }

    [Theory]
    [InlineData("tool", "text")]
    [InlineData("user", "")]
    [InlineData("user", "   ")]
    [InlineData(null, "text")]
    [InlineData("user", null)]
    public void should_refuse_a_turn_that_is_not_one(string? role, string? text)
    {
        AskFor("c1");
        var result = Subject().Handle(ConversationOf("c1", new PushedTurn("user", "fine"), new PushedTurn(role, text)));

        result.Accepted.Should().BeFalse();
        _inbox.Has("c1").Should().BeFalse("nothing of a refused conversation is kept");
    }

    [Fact]
    public void should_refuse_a_conversation_with_no_turns_too_many_or_too_long()
    {
        AskFor("c1");
        Subject().Handle(ConversationOf("c1")).Accepted.Should().BeFalse();
        Subject().Handle(new ExtensionPushRequest("conversation", null, "c1", null, null, null, null)).Accepted.Should().BeFalse();
        Subject().Handle(ConversationOf("c1", new PushedTurn("user", new string('x', ExtensionService.MaxConversationLength + 1)))).Accepted.Should().BeFalse("one turn may be the whole conversation, no more");
        var heavy = Enumerable.Range(0, 2).Select(_ => new PushedTurn("user", new string('x', (ExtensionService.MaxConversationLength / 2) + 1))).ToArray();
        Subject().Handle(ConversationOf("c1", heavy)).Accepted.Should().BeFalse("the whole conversation is bounded by what a request holds");
    }

    [Fact]
    public void should_refuse_a_conversation_with_an_id_that_is_not_one()
    {
        Subject().Handle(ConversationOf("not an id", new PushedTurn("user", "x"))).Accepted.Should().BeFalse();
        Subject().Handle(ConversationOf(null, new PushedTurn("user", "x"))).Accepted.Should().BeFalse();
    }

    [Fact]
    public void should_not_say_in_its_answer_what_it_was_told()
    {
        AskFor("c1");
        var result = Subject().Handle(ConversationOf("c1", new PushedTurn("tool", "a secret sentence of a conversation")));

        result.Problem.Should().NotContain("secret").And.NotContain("c1");
    }

    [Theory]
    [InlineData(ExtensionBrokenSteps.Page)]
    [InlineData(ExtensionBrokenSteps.List)]
    public async Task should_take_the_word_that_the_page_is_not_what_the_extension_knows_and_ask_for_a_pass_at_once(string step)
    {
        var result = Subject().Handle(new ExtensionPushRequest("broken", null, null, null, null, null, "1.0.0", step));

        result.Accepted.Should().BeTrue();
        _inbox.Session.Should().Be(new ExtensionSession(true, "1.0.0", _clock.GetUtcNow(), step));
        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeTrue("the page says it at once");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Page")]
    [InlineData("a sentence that the page said")]
    public void should_refuse_a_broken_page_at_a_step_that_is_not_one_of_the_three_and_not_repeat_it(string? step)
    {
        var result = Subject().Handle(new ExtensionPushRequest("broken", null, null, null, null, null, null, step));

        result.Accepted.Should().BeFalse();
        result.Problem.Should().NotContain("sentence");
        _inbox.Session.Should().BeNull();
    }

    [Fact]
    public async Task should_ask_for_a_pass_when_the_page_is_known_again_after_it_was_not_even_if_nobody_changed_sides()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, null));
        await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken);
        subject.Handle(new ExtensionPushRequest("broken", null, null, null, null, null, null, ExtensionBrokenSteps.Page));
        await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken);

        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, null));

        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeTrue("a page that is known again is news");
        _inbox.Session!.Broken.Should().BeNull();
    }

    [Fact]
    public void should_choose_what_to_open_only_among_the_conversations_that_a_pass_looks_at()
    {
        var result = Subject(maxListed: 2, backfill: 0).Handle(ListOf(Item("a"), Item("b"), Item("c"), Item("d")));

        result.Open.Should().Equal("a", "b");
    }

    [Fact]
    public void should_take_a_list_a_turn_and_a_conversation_of_exactly_the_largest_size_that_is_allowed()
    {
        AskFor("c1", "c2", "c3");
        var subject = Subject();

        subject.Handle(ListOf([.. Enumerable.Range(0, ExtensionService.MaxPushedItems).Select(i => Item($"c{i}"))])).Accepted.Should().BeTrue();
        subject.Handle(ConversationOf("c1", new PushedTurn("user", new string('x', ExtensionService.MaxConversationLength)))).Accepted.Should().BeTrue("a turn is never what refuses a conversation: it is cut further on");
        subject.Handle(ConversationOf("c2", [.. Enumerable.Range(0, 20_000).Select(_ => new PushedTurn("user", "x"))])).Accepted.Should().BeTrue("a long conversation is not refused for its number of turns");
        var whole = Enumerable.Range(0, 2).Select(_ => new PushedTurn("user", new string('x', ExtensionService.MaxConversationLength / 2))).ToArray();
        subject.Handle(ConversationOf("c3", whole)).Accepted.Should().BeTrue("the whole conversation may be as long as the bound says");
    }

    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void should_take_an_id_of_sixty_four_characters_and_not_of_sixty_five(int length, bool accepted)
    {
        var id = new string('a', length);

        Subject().Handle(ListOf(Item(id))).Accepted.Should().Be(accepted);
        Subject().Handle(ConversationOf(id, new PushedTurn("user", "x"))).Accepted.Should().Be(accepted);
    }

    [Fact]
    public void should_refuse_a_conversation_that_it_did_not_ask_for_and_keep_nothing_of_it()
    {
        var result = Subject().Handle(ConversationOf("c1", new PushedTurn("user", "hi")));

        result.Accepted.Should().BeFalse();
        _inbox.Has("c1").Should().BeFalse();
    }

    [Fact]
    public void should_take_a_conversation_once_for_each_time_it_asked_for_it()
    {
        AskFor("c1");
        Subject().Handle(ConversationOf("c1", new PushedTurn("user", "hi"))).Accepted.Should().BeTrue();
        _inbox.Take("c1");

        Subject().Handle(ConversationOf("c1", new PushedTurn("user", "hi"))).Accepted.Should().BeFalse("it was taken by the pass: the extension has to be asked again");
    }

    [Fact]
    public void should_forget_what_it_asked_for_and_what_nobody_took_after_an_hour()
    {
        AskFor("c1", "c2");
        Subject().Handle(ConversationOf("c1", new PushedTurn("user", "hi")));
        _clock.Advance(ExtensionInbox.HeldFor + TimeSpan.FromMinutes(1));

        Subject().Handle(ListOf(Item("c3")));

        _inbox.Has("c1").Should().BeFalse("nothing took it in an hour");
        _inbox.WasAsked("c2").Should().BeFalse();
        _inbox.WasAsked("c3").Should().BeTrue();
    }

    [Fact]
    public void should_keep_nothing_of_the_conversations_when_nobody_is_signed_in_any_more()
    {
        AskFor("c1");
        Subject().Handle(ConversationOf("c1", new PushedTurn("user", "hi")));

        Subject().Handle(new ExtensionPushRequest("state", false, null, null, null, null, null));

        _inbox.Has("c1").Should().BeFalse();
        _inbox.WasAsked("c1").Should().BeFalse();
        _inbox.List().Should().BeEmpty();
    }

    [Fact]
    public void should_not_cut_a_character_in_two_when_it_cuts_a_title_and_should_refuse_a_missing_list()
    {
        Subject().Handle(ListOf(Item("a", new string('t', ExtensionService.MaxTitleLength - 1) + "\U0001F600"))).Accepted.Should().BeTrue();
        _inbox.List().Single().Title.Should().Be(new string('t', ExtensionService.MaxTitleLength - 1));

        Subject().Handle(new ExtensionPushRequest("list", null, null, null, null, null, null)).Problem.Should().Be("A list holds items.");
    }

    [Fact]
    public void should_take_a_conversation_whose_title_is_missing_or_too_long_without_telling_it_apart()
    {
        AskFor("c1", "c2");

        Subject().Handle(new ExtensionPushRequest("conversation", null, "c1", null, null, [new PushedTurn("user", "x")], null)).Accepted.Should().BeTrue();
        Subject().Handle(new ExtensionPushRequest("conversation", null, "c2", new string('t', ExtensionService.MaxTitleLength + 50), null, [new PushedTurn("user", "x")], null)).Accepted.Should().BeTrue();
    }

    private ExtensionPushResult NoTurns(string? id) => Subject().Handle(new ExtensionPushRequest("broken", null, id, null, null, null, "1.0.0", ExtensionBrokenSteps.Turns));

    [Fact]
    public async Task should_not_call_the_reader_broken_for_one_conversation_without_a_turn_but_for_three_in_a_row()
    {
        AskFor("c1", "c2", "c3");
        NoTurns("c1").Accepted.Should().BeTrue();
        NoTurns("c2").Accepted.Should().BeTrue();
        (_inbox.Session?.Broken).Should().BeNull("a conversation with nothing to read is not a page that changed");
        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeFalse();

        NoTurns("c3").Accepted.Should().BeTrue();

        _inbox.Session!.Broken.Should().Be(ExtensionBrokenSteps.Turns);
        (await _trigger.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    [Fact]
    public void should_stop_asking_for_a_conversation_that_has_nothing_to_read_and_forget_that_a_conversation_was_read_in_between()
    {
        AskFor("c1", "c3", "c4");
        NoTurns("c1");

        Subject().Handle(ListOf(Item("c2"), Item("c1"))).Open.Should().Equal("c2");

        AskFor("c2");
        Subject().Handle(ConversationOf("c2", new PushedTurn("user", "hi")));
        AskFor("c3", "c4");
        NoTurns("c3");
        NoTurns("c4");
        (_inbox.Session?.Broken).Should().BeNull("one was read after the first: they are not in a row");
    }

    [Fact]
    public void should_mask_a_secret_in_a_turn_before_the_inbox_keeps_it()
    {
        var key = "ghp_" + new string('a', 36);
        AskFor("c1");

        Subject().Handle(new ExtensionPushRequest("conversation", null, "c1", "About " + key, null, [new PushedTurn("user", "export PASSWORD=hunter2hunter2 and " + key)], "1.0.0"));
        var held = _inbox.Take("c1")!.Turns;

        held.Single().Text.Should().Be("export PASSWORD=[masked] and [masked:github-token]");
        held.Single().Text.Should().NotContain("hunter2").And.NotContain(key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not an id")]
    public void should_refuse_a_conversation_without_a_turn_whose_id_is_not_one(string? id)
    {
        NoTurns(id).Accepted.Should().BeFalse();
    }

    [Fact]
    public void should_refuse_the_word_that_a_conversation_has_no_turn_when_it_was_not_asked_for()
    {
        NoTurns("c1").Accepted.Should().BeFalse();
        NoTurns("c2").Accepted.Should().BeFalse();
        NoTurns("c3").Accepted.Should().BeFalse();

        _inbox.Session.Should().BeNull("made-up conversations cannot make the reader broken");
    }

    [Fact]
    public void should_keep_the_turns_broken_when_a_good_list_comes_after_and_say_it_is_no_news()
    {
        AskFor("c1", "c2", "c3");
        NoTurns("c1");
        NoTurns("c2");
        NoTurns("c3");

        Subject().Handle(ListOf(Item("c1"), Item("c4")));

        _inbox.Session!.Broken.Should().Be(ExtensionBrokenSteps.Turns, "a list says nothing of the turns");
    }

    [Fact]
    public void should_refuse_a_list_or_a_conversation_that_holds_a_null_and_keep_nothing()
    {
        Subject().Handle(new ExtensionPushRequest("list", null, null, null, [Item("a"), null], null, null)).Accepted.Should().BeFalse();
        AskFor("c1");
        Subject().Handle(new ExtensionPushRequest("conversation", null, "c1", null, null, [new PushedTurn("user", "x"), null], null)).Accepted.Should().BeFalse();

        _inbox.Has("c1").Should().BeFalse();
    }

    [Fact]
    public void should_keep_who_is_signed_in_from_the_labels_of_the_account_button_and_forget_it_when_nobody_is()
    {
        var subject = Subject();

        subject.Handle(new ExtensionPushRequest("list", null, null, null, [Item("c1a2b3")], null, "1.0.0", Labels: ["Google Account: Jane Doe (jane@example.org)", "not a label"]));

        _inbox.Session!.Account.Should().Be(new Geminarr.Core.Browser.AccountIdentity("Jane Doe", "jane@example.org"));

        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, "1.0.0"));

        _inbox.Session!.Account.Should().BeNull();
    }

    [Fact]
    public void should_read_no_more_than_a_few_labels_and_nothing_that_is_not_a_label()
    {
        var labels = Enumerable.Range(0, 20).Select(_ => (string?)"nothing").Append("Google Account: Late (late@example.org)").ToList();

        Subject().Handle(new ExtensionPushRequest("list", null, null, null, [Item("c1a2b3")], null, "1.0.0", Labels: labels));

        _inbox.Session!.Account.Should().BeNull("the label that counts came after the few that are read");
    }

    [Fact]
    public void should_answer_a_heartbeat_with_what_it_asks_of_the_extension_and_take_nothing_else_from_it()
    {
        var subject = Subject();

        var nothingKnown = subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0"));
        nothingKnown.Should().BeEquivalentTo(ExtensionPushResult.Hints(round: true, signOut: false), "after a restart nothing is known: a round is asked for");
        _inbox.Session.Should().BeNull("a heartbeat says nothing of the session");

        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0")).Should().BeEquivalentTo(ExtensionPushResult.Hints(false, false));

        _inbox.RequestRound();
        subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0")).Round.Should().BeTrue();
        subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0")).Round.Should().BeFalse("a round that was asked for is asked once");

        _inbox.RequestSignOut();
        subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0")).SignOut.Should().BeTrue();
    }

    [Fact]
    public void should_ask_no_round_of_the_extension_while_the_reading_is_paused_but_still_ask_the_sign_out_and_a_round_the_operator_asked()
    {
        var subject = Subject();
        _connection.Paused(until: null);

        subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0")).Round.Should().BeFalse("the page of the assistant is not visited for nobody while the reading is paused");
        _inbox.BeginSigningIn(_clock.GetUtcNow());
        subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0")).Round.Should().BeFalse("not even for a sign-in");

        _inbox.RequestRound();
        _inbox.RequestSignOut();
        var asked = subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0"));
        asked.Round.Should().BeTrue("the operator asked for this one");
        asked.SignOut.Should().BeTrue();

        _connection.Resumed();
        _clock.Advance(TimeSpan.FromMinutes(16));
        subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0")).Round.Should().BeTrue("the interval is over and the reading is back");
    }

    [Fact]
    public void should_ask_for_rounds_while_a_person_signs_in_and_stop_when_somebody_is()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, "1.0.0"));
        _inbox.BeginSigningIn(_clock.GetUtcNow());
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");

        subject.Handle(hello).Round.Should().BeFalse("what it said is fresh");
        _clock.Advance(TimeSpan.FromSeconds(25));
        subject.Handle(hello).Round.Should().BeTrue("a person is signing in and what it said is old");

        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _clock.Advance(TimeSpan.FromSeconds(25));
        subject.Handle(hello).Round.Should().BeFalse("somebody is signed in: the sign-in is over");
        _inbox.SigningIn(_clock.GetUtcNow()).Should().BeFalse();
    }

    private static ExtensionPushRequest Listen() => new("listen", null, null, null, null, null, "1.0.0");

    [Fact]
    public void should_keep_the_seconds_of_a_test_stack_while_the_history_is_walked()
    {
        var subject = Subject(testSeconds: 5);
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _inbox.WalkingHistory = true;

        _clock.Advance(TimeSpan.FromSeconds(5));
        var answer = subject.Handle(new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0"));

        answer.Round.Should().BeTrue("the pace of the history, a minute, is replaced too");
    }

    [Fact]
    public async Task should_ask_for_a_round_after_the_seconds_of_a_test_stack_and_hold_a_waiting_request_no_longer()
    {
        var subject = Subject(testSeconds: 5);
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        var waiting = subject.HandleAsync(Listen(), TestContext.Current.CancellationToken);
        waiting.IsCompleted.Should().BeFalse("the interval is not over");

        _clock.Advance(TimeSpan.FromSeconds(5));
        var answer = await waiting.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        answer.Round.Should().BeTrue("the request is held for the interval of the rounds, not for longer");
    }

    [Fact]
    public async Task should_answer_a_request_that_waits_at_once_when_the_operator_asks_for_a_sign_out_while_it_waits()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _clock.Advance(TimeSpan.FromMinutes(1));
        var waiting = subject.HandleAsync(Listen(), TestContext.Current.CancellationToken);
        waiting.IsCompleted.Should().BeFalse("nothing is asked of the extension: it waits");

        _inbox.RequestSignOut();
        var answer = await waiting.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        answer.SignOut.Should().BeTrue();
        answer.Round.Should().BeFalse();
    }

    [Fact]
    public async Task should_answer_a_request_that_waits_with_nothing_after_the_delay_and_at_once_when_something_is_asked_already()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _clock.Advance(TimeSpan.FromMinutes(1));
        var waiting = subject.HandleAsync(Listen(), TestContext.Current.CancellationToken);

        _clock.Advance(ExtensionService.ListenFor + TimeSpan.FromSeconds(1));
        var nothing = await waiting.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        nothing.Should().BeEquivalentTo(ExtensionPushResult.Hints(false, false));
        _inbox.RequestRound();
        var asked = await subject.HandleAsync(Listen(), TestContext.Current.CancellationToken);
        asked.Round.Should().BeTrue("a round that was asked for is answered without waiting");
    }

    [Fact]
    public async Task should_not_send_a_sign_out_again_at_once_to_a_request_that_waits_but_after_two_minutes()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _clock.Advance(TimeSpan.FromMinutes(1));
        _inbox.RequestSignOut();
        (await subject.HandleAsync(Listen(), TestContext.Current.CancellationToken)).SignOut.Should().BeTrue();

        var waiting = subject.HandleAsync(Listen(), TestContext.Current.CancellationToken);
        waiting.IsCompleted.Should().BeFalse("it was sent and is not confirmed: the request waits instead of coming back at once, again and again");
        _clock.Advance(ExtensionService.ListenFor + TimeSpan.FromSeconds(1));
        (await waiting.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).SignOut.Should().BeFalse("the two minutes have not passed");
        _clock.Advance(TimeSpan.FromMinutes(2));
        (await subject.HandleAsync(Listen(), TestContext.Current.CancellationToken)).SignOut.Should().BeTrue("two minutes later it is sent again");
    }

    [Fact]
    public async Task should_hold_only_a_few_requests_that_wait_and_refuse_to_wait_for_another_reader()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _clock.Advance(TimeSpan.FromMinutes(1));
        var held = Enumerable.Range(0, 8).Select(_ => subject.HandleAsync(Listen(), TestContext.Current.CancellationToken)).ToList();

        var ninth = await subject.HandleAsync(Listen(), TestContext.Current.CancellationToken);

        ninth.Accepted.Should().BeFalse("no more than eight wait: the ninth is refused at once, and the extension waits longer before it asks again");
        held.Should().OnlyContain(task => !task.IsCompleted);
        (await Subject(ReaderKind.None).HandleAsync(Listen(), TestContext.Current.CancellationToken)).Accepted.Should().BeFalse();
        _inbox.RequestSignOut();
        await Task.WhenAll(held).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task should_answer_nothing_when_the_extension_goes_away_while_its_request_waits()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _clock.Advance(TimeSpan.FromMinutes(1));
        using var gone = new CancellationTokenSource();

        var waiting = subject.HandleAsync(Listen(), gone.Token);
        await gone.CancelAsync();

        (await waiting.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Should().BeEquivalentTo(ExtensionPushResult.Hints(false, false));
    }

    [Fact]
    public void should_ask_for_a_round_at_once_when_a_page_loads_in_front_of_a_person_who_signs_in()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, "1.0.0"));
        _inbox.BeginSigningIn(_clock.GetUtcNow());
        var page = new ExtensionPushRequest("page", null, null, null, null, null, "1.0.0");
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");

        _clock.Advance(TimeSpan.FromSeconds(5));
        subject.Handle(hello).Round.Should().BeFalse("the heartbeat waits for twenty seconds");
        subject.Handle(page).Round.Should().BeTrue("a page has just loaded: the sign-in may have ended on it");
        _clock.Advance(TimeSpan.FromSeconds(1));
        subject.Handle(page).Round.Should().BeFalse("a round that was just asked for is not asked again");
    }

    [Fact]
    public void should_not_ask_for_a_round_when_a_page_loads_and_nobody_is_signing_in()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _clock.Advance(TimeSpan.FromMinutes(1));

        subject.Handle(new ExtensionPushRequest("page", null, null, null, null, null, "1.0.0")).Round.Should().BeFalse("the interval of the rounds is not over");
    }

    [Fact]
    public void should_give_up_a_pending_sign_out_only_when_the_operator_cancels_it()
    {
        var subject = Subject();
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _inbox.RequestSignOut();
        subject.Handle(hello).SignOut.Should().BeTrue();

        _inbox.BeginSigningIn(_clock.GetUtcNow());
        subject.Handle(hello).SignOut.Should().BeTrue("a person opening the desktop does not give a pending sign-out up");

        _inbox.CancelSignOut();

        subject.Handle(hello).SignOut.Should().BeFalse("a sign-out that never completes must not be a loop that nothing can stop");
        _inbox.SignOutPending.Should().BeFalse();
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _inbox.Disconnected.Should().BeFalse("somebody signed in");
    }

    [Fact]
    public void should_not_say_signing_in_after_the_operator_disconnected()
    {
        var subject = Subject();
        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, "1.0.0"));
        _inbox.BeginSigningIn(_clock.GetUtcNow());
        _inbox.SigningIn(_clock.GetUtcNow()).Should().BeTrue();

        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _inbox.BeginSigningIn(_clock.GetUtcNow());
        _clock.Advance(TimeSpan.FromSeconds(1));
        _inbox.RequestSignOut();

        _inbox.SigningIn(_clock.GetUtcNow()).Should().BeFalse("a person is not signing in: the operator has just signed the account out");
    }

    [Fact]
    public void should_not_take_a_round_that_began_before_the_sign_out_for_somebody_signing_in_again()
    {
        var subject = Subject();
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _inbox.RequestSignOut();

        // The list of a round that read the page before the cookies were deleted arrives after the operator disconnected.
        subject.Handle(ListOf(Item("c1a2b3")));

        _inbox.Disconnected.Should().BeTrue("the page that was read is the page before the sign-out");
        subject.Handle(hello).SignOut.Should().BeTrue("the extension is still asked to sign the account out");

        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, "1.0.0"));
        _inbox.Disconnected.Should().BeTrue("nobody is signed in: still disconnected");
        subject.Handle(ListOf(Item("c1a2b3")));
        _inbox.Disconnected.Should().BeFalse("somebody signed in after the sign-out was over");
    }

    [Fact]
    public void should_ask_for_the_sign_out_until_the_extension_says_that_nobody_is_signed_in_however_long_that_takes()
    {
        var subject = Subject();
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _inbox.RequestSignOut();
        subject.Handle(hello).SignOut.Should().BeTrue();
        _inbox.SignOutPending.Should().BeTrue();

        _clock.Advance(TimeSpan.FromHours(3));
        subject.Handle(hello).SignOut.Should().BeTrue("the browser may have been off: the request is not dropped after a while");

        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, "1.0.0"));
        subject.Handle(hello).SignOut.Should().BeFalse("nobody is signed in: it is done");
        _inbox.SignOutPending.Should().BeFalse();
        _inbox.Disconnected.Should().BeTrue("and nothing is read until somebody signs in again");
    }

    [Fact]
    public void should_stop_saying_that_a_person_is_signing_in_after_ten_minutes()
    {
        var subject = Subject();
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        subject.Handle(new ExtensionPushRequest("state", false, null, null, null, null, "1.0.0"));
        _inbox.BeginSigningIn(_clock.GetUtcNow());

        _clock.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));

        _inbox.SigningIn(_clock.GetUtcNow()).Should().BeFalse();
        subject.Handle(hello).Round.Should().BeFalse("what it said is older than twenty seconds, but nobody is signing in any more, and the rounds are every fifteen minutes");
    }

    [Fact]
    public void should_not_take_a_conversation_that_was_asked_for_before_the_operator_disconnected()
    {
        var subject = Subject();
        AskFor("c1a2b3");

        _inbox.RequestSignOut();

        subject.Handle(ConversationOf("c1a2b3", new PushedTurn("user", "Hello"))).Accepted.Should().BeFalse("nothing is asked any longer after a disconnect");
    }

    [Fact]
    public void should_not_send_the_extension_to_an_assistant_that_does_not_answer_at_every_heartbeat()
    {
        var subject = Subject(roundMinutes: 10);
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));
        _clock.Advance(TimeSpan.FromMinutes(10));
        subject.Handle(hello).Round.Should().BeTrue("a round is due");

        // The page does not answer (a block): the extension says nothing more of the session, and is not asked again at every heartbeat.
        _clock.Advance(TimeSpan.FromSeconds(30));
        subject.Handle(hello).Round.Should().BeFalse();
        _clock.Advance(TimeSpan.FromMinutes(5));
        subject.Handle(hello).Round.Should().BeFalse("not before the interval is over again");
        _clock.Advance(TimeSpan.FromMinutes(5));
        subject.Handle(hello).Round.Should().BeTrue("the interval is over");
    }

    [Fact]
    public void should_not_ask_for_a_round_at_every_heartbeat_while_nothing_is_known_after_a_restart()
    {
        var subject = Subject();
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");

        subject.Handle(hello).Round.Should().BeTrue("nothing is known: a round is asked for at once");
        _clock.Advance(TimeSpan.FromSeconds(30));
        subject.Handle(hello).Round.Should().BeFalse("the assistant is not visited at every heartbeat when it does not answer");
        _clock.Advance(TimeSpan.FromMinutes(14));
        subject.Handle(hello).Round.Should().BeFalse("nor every two minutes: a block lasts longer when it is met by a visit at every pace faster than the interval");
        _clock.Advance(TimeSpan.FromMinutes(1));
        subject.Handle(hello).Round.Should().BeTrue("the interval is over");
    }

    [Fact]
    public void should_ask_for_a_round_when_what_the_extension_said_last_is_older_than_the_interval_of_the_rounds()
    {
        var subject = Subject(roundMinutes: 10);
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        subject.Handle(new ExtensionPushRequest("state", true, null, null, null, null, "1.0.0"));

        _clock.Advance(TimeSpan.FromMinutes(9));
        subject.Handle(hello).Round.Should().BeFalse("it said something nine minutes ago");

        _clock.Advance(TimeSpan.FromMinutes(1));
        subject.Handle(hello).Round.Should().BeTrue("ten minutes: a round is due");
    }

    [Fact]
    public void should_mask_a_secret_in_a_title_that_straddles_the_cut_before_cutting()
    {
        // Built here: no file holds the shape of a token.
        var secret = "gh" + "p_" + new string('a', 36);
        var title = new string('x', ExtensionService.MaxTitleLength - 10) + " " + secret + " and more";

        Subject().Handle(ListOf(Item("c1a2b3", title))).Accepted.Should().BeTrue();

        var kept = _inbox.List().Single().Title!;
        kept.Length.Should().BeLessThanOrEqualTo(ExtensionService.MaxTitleLength);
        kept.Should().NotContain("gh" + "p_", "no head of the token stays when the cut falls in the middle of it");
        kept.Should().Contain("[masked");
    }

    [Theory]
    [InlineData(32, true)]
    [InlineData(33, false)]
    public void should_keep_a_version_of_at_most_the_longest_length(int length, bool kept)
    {
        var version = "1." + new string('0', length - 2);

        Subject().Handle(new ExtensionPushRequest("state", true, null, null, null, null, version)).Accepted.Should().BeTrue();

        (_inbox.Session!.Version is not null).Should().Be(kept);
    }

    [Fact]
    public void should_take_a_null_label_for_no_label_and_read_the_one_that_follows()
    {
        Subject().Handle(new ExtensionPushRequest("list", null, null, null, [Item("c1a2b3")], null, "1.0.0", Labels: [null, "Google Account: Jane Doe (jane@example.org)"]));

        _inbox.Session!.Account.Should().Be(new Geminarr.Core.Browser.AccountIdentity("Jane Doe", "jane@example.org"));
    }

    [Fact]
    public void should_ask_for_nothing_and_take_nothing_while_the_operators_disconnect_stands()
    {
        var subject = Subject();
        subject.Handle(ListOf(Item("c1a2b3")));
        AskFor("c1a2b3");
        _inbox.RequestSignOut();

        var list = subject.Handle(ListOf(Item("c1a2b3"), Item("d2b3c4")));

        list.Accepted.Should().BeTrue();
        list.Open.Should().BeEmpty("the page that is shown is not a session that is read, whatever it shows");
        AskFor("c1a2b3");
        subject.Handle(ConversationOf("c1a2b3", new PushedTurn("user", "Hello"))).Accepted.Should().BeFalse("a conversation that arrives after the disconnect is refused");
    }

    [Fact]
    public void should_ask_for_the_history_at_its_own_pace_while_a_list_holds_conversations_that_were_never_read_and_go_back_to_the_usual_one_after()
    {
        var subject = Subject(maxListed: 2, backfill: 3);
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        subject.Handle(ListOfMany(10)).Open.Should().Contain("c2", "the history is asked for");
        _clock.Advance(TimeSpan.FromMinutes(1));

        subject.Handle(hello).Round.Should().BeTrue("the history is walked: the next round comes after a minute, not fifteen");

        foreach (var id in Enumerable.Range(0, 10).Select(index => $"c{index}"))
        {
            _conversations.Save(new ConversationRecord(id, ConversationLines.TitleHashOf("T"), _clock.GetUtcNow(), _clock.GetUtcNow(), null, int.Parse(id[1..], System.Globalization.CultureInfo.InvariantCulture), 1, 1, null, 0, ConversationSources.Web, ConversationStates.Synced, null));
        }

        subject.Handle(ListOfMany(10));
        _clock.Advance(TimeSpan.FromMinutes(1));
        subject.Handle(hello).Round.Should().BeFalse("everything is known: back to the usual pace");
    }

    [Fact]
    public void should_ask_for_the_history_at_the_pace_that_is_set()
    {
        var subject = Subject(maxListed: 2, backfill: 3, historyMinutes: 3);
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        subject.Handle(ListOfMany(10));

        _clock.Advance(TimeSpan.FromMinutes(2));
        subject.Handle(hello).Round.Should().BeFalse("the pace of the history is three minutes here");
        _clock.Advance(TimeSpan.FromMinutes(1));
        subject.Handle(hello).Round.Should().BeTrue();
    }

    [Fact]
    public void should_keep_the_usual_pace_when_a_list_asks_for_nothing_of_the_history_or_the_operator_disconnected()
    {
        var hello = new ExtensionPushRequest("hello", null, null, null, null, null, "1.0.0");
        Subject(maxListed: 40, backfill: 3).Handle(ListOfMany(10));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Subject().Handle(hello).Round.Should().BeFalse("every conversation of the list is a recent one: there is no history to walk");

        Subject(maxListed: 2, backfill: 3).Handle(ListOfMany(10));
        _inbox.RequestSignOut();
        _clock.Advance(TimeSpan.FromMinutes(1));
        Subject().Handle(hello).Round.Should().BeFalse("the operator disconnected: the page is not visited at the pace of the history");
    }
}

