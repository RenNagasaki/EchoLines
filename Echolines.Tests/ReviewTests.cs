using Echolines.Server.Data.Entities;
using Echolines.Server.Services;
using Microsoft.EntityFrameworkCore;

namespace Echolines.Tests;

/// <summary>Phase 4 (manual release below the threshold) and Phase 6 (the origin views).</summary>
public class ReviewTests
{
    private static LineReviewService Review(IngestTestHarness h, out Echolines.Server.Data.EcholinesDbContext db)
    {
        db = h.NewContext();
        return new LineReviewService(db, h.Clock);
    }

    [Fact]
    public async Task Operator_can_release_a_line_that_only_one_installation_ever_reported()
    {
        using var h = new IngestTestHarness();
        await h.SubmitLive(IngestTestHarness.InstallA, IngestTestHarness.Line());

        int id;
        await using (var db = h.NewContext())
            id = (await db.PendingLines.SingleAsync()).Id;

        await using (var db = h.NewContext())
            Assert.Equal(1, await new LineReviewService(db, h.Clock).ApproveAsync([id]));

        await using var check = h.NewContext();
        var line = await check.Lines.SingleAsync();
        Assert.Equal(1, line.SourceCount);
        Assert.True(line.SeenLive);
        Assert.False(line.OriginOperator);
        Assert.Equal(PendingState.Promoted, (await check.PendingLines.SingleAsync()).State);
    }

    [Fact]
    public async Task Turning_an_entry_down_keeps_the_row_and_takes_it_out_of_the_default_view()
    {
        using var h = new IngestTestHarness();
        await h.SubmitLive(IngestTestHarness.InstallA, IngestTestHarness.Line());

        int id;
        await using (var db = h.NewContext())
            id = (await db.PendingLines.SingleAsync()).Id;

        await using (var db = h.NewContext())
            Assert.Equal(1, await new LineReviewService(db, h.Clock).RejectAsync([id]));

        await using var check = h.NewContext();
        var review = new LineReviewService(check, h.Clock);

        Assert.Empty((await review.QueryPendingAsync(new PendingFilter())).Items);
        Assert.Single((await review.QueryPendingAsync(new PendingFilter { State = PendingState.Rejected })).Items);
        Assert.Equal(1, await check.PendingLines.CountAsync());
    }

    [Fact]
    public async Task Releasing_something_the_Drive_import_already_holds_merges_instead_of_failing()
    {
        using var h = new IngestTestHarness();
        var submitted = IngestTestHarness.Line();
        await h.SubmitLive(IngestTestHarness.InstallA, submitted);

        // The operator imported the same line from the old Drive stock in the meantime. The unique index
        // would reject a second insert, so the release has to fold the vote into the existing row.
        int id;
        await using (var db = h.NewContext())
        {
            db.Lines.Add(new Line
            {
                Lang = "en",
                NpcName = "Alphinaud Leveilleur",
                Text = submitted.Text!,
                TextHash = LineKey.FromText(submitted.Text!),
                FirstSeenUtc = h.Clock.GetUtcNow().UtcDateTime,
                LastSeenUtc = h.Clock.GetUtcNow().UtcDateTime,
                OriginOperator = true,
            });
            await db.SaveChangesAsync();
            id = (await db.PendingLines.SingleAsync()).Id;
        }

        await using (var db = h.NewContext())
            await new LineReviewService(db, h.Clock).ApproveAsync([id]);

        await using var check = h.NewContext();
        var line = await check.Lines.SingleAsync();
        Assert.True(line.SeenLive);
        Assert.True(line.OriginOperator);
        Assert.Equal(1, line.SourceCount);
    }

    [Fact]
    public async Task Releasing_an_already_decided_entry_does_nothing()
    {
        using var h = new IngestTestHarness();
        await h.SubmitLive(IngestTestHarness.InstallA, IngestTestHarness.Line());

        int id;
        await using (var db = h.NewContext())
            id = (await db.PendingLines.SingleAsync()).Id;

        await using (var db = h.NewContext())
            await new LineReviewService(db, h.Clock).RejectAsync([id]);

        await using (var db = h.NewContext())
            Assert.Equal(0, await new LineReviewService(db, h.Clock).ApproveAsync([id]));

        await using var check = h.NewContext();
        Assert.Empty(check.Lines);
    }

    [Fact]
    public async Task Harvest_gap_view_shows_exactly_the_lines_no_harvest_has_delivered()
    {
        using var h = new IngestTestHarness(promotionThreshold: 1);

        await h.SubmitLive(IngestTestHarness.InstallA, IngestTestHarness.Line("Only a player has heard this."));
        await h.SubmitHarvest(IngestTestHarness.InstallA, IngestTestHarness.Line("Only the game files know this."));

        await using var db = h.NewContext();
        var review = new LineReviewService(db, h.Clock);

        var gap = await review.QueryLinesAsync(new LineFilter { View = LineView.HarvestGap });
        Assert.Equal("Only a player has heard this.", Assert.Single(gap.Items).Text);

        var unseen = await review.QueryLinesAsync(new LineFilter { View = LineView.NeverEncountered });
        Assert.Equal("Only the game files know this.", Assert.Single(unseen.Items).Text);

        var counts = await review.GetCountsAsync();
        Assert.Equal(2, counts.Lines);
        Assert.Equal(1, counts.HarvestGap);
        Assert.Equal(1, counts.NeverEncountered);
        Assert.Equal(0, counts.OperatorOnly);
    }

    [Fact]
    public async Task Paging_covers_every_entry_exactly_once()
    {
        using var h = new IngestTestHarness();

        for (var i = 0; i < 25; i++)
            await h.SubmitLive(IngestTestHarness.InstallA, IngestTestHarness.Line($"Line number {i}."));

        await using var db = h.NewContext();
        var review = new LineReviewService(db, h.Clock);

        var seen = new HashSet<int>();
        var first = await review.QueryPendingAsync(new PendingFilter { PageSize = 10 });
        Assert.Equal(25, first.Total);
        Assert.Equal(3, first.PageCount);

        for (var page = 0; page < first.PageCount; page++)
        {
            var result = await review.QueryPendingAsync(new PendingFilter { PageSize = 10, PageIndex = page });
            foreach (var item in result.Items)
                Assert.True(seen.Add(item.Id), "an entry showed up on two pages");
        }

        Assert.Equal(25, seen.Count);
    }
}
