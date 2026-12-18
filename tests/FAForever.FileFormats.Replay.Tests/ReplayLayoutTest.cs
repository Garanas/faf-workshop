namespace FAForever.FileFormats.Replay.Tests;

[TestClass]
public class ReplayLayoutTest
{
    [TestMethod]
    [DataRow("assets/faforever/23225104.fafreplay")]
    [DataRow("assets/faforever/mods.fafreplay")]
    [DataRow("assets/faforever/gzip/20802415.fafreplay")]
    [DataRow("assets/faforever/gzip/22451957.fafreplay")]
    [DataRow("assets/faforever/zstd/22338092.fafreplay")]
    [DataRow("assets/scfa/22338092.scfareplay")]
    [DataRow("assets/scfa/balthazar-01.SCFAReplay")]
    public void ReadsSectionsThatCoverEveryByte(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);

        ReplayLayout layout = ReplayLoader.ReadLayout(new MemoryStream(bytes));

        AssertCover(layout.File, 0, bytes.Length, "the file", allowSkipped: false);
        long streamLength = layout.Stream[^1].Offset + layout.Stream[^1].Length;
        AssertCover(layout.Stream, 0, streamLength, "the stream", allowSkipped: false);
        CollectionAssert.AreEqual(new[] { "header", "body" }, layout.Stream.Select(section => section.Name).ToList());
    }

    [TestMethod]
    [DataRow("assets/faforever/23225104.fafreplay")]
    [DataRow("assets/faforever/gzip/20802415.fafreplay")]
    [DataRow("assets/scfa/22338092.scfareplay")]
    public void FramesTheMessagesTheLoaderReads(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        Replay replay = ReplayLoader.LoadReplayFromDisk(file);

        ReplayLayout layout = ReplayLoader.ReadLayout(new MemoryStream(bytes));

        // Every message becomes an input except those that only move the loop's state.
        IReadOnlyList<ReplaySection> messages = layout.Stream.Single(section => section.Name == "body").Children;
        int inputs = messages.Count(message =>
            !message.Detail!.StartsWith("Advance", StringComparison.Ordinal)
            && !message.Detail.StartsWith("SetCommandSource", StringComparison.Ordinal)
            && !message.Detail.StartsWith("VerifyChecksum", StringComparison.Ordinal));
        Assert.AreEqual(replay.Body.UserInput.Count, inputs);
    }

    [TestMethod]
    public void EndsTheHeaderWhereTheLoaderStartsTheBody()
    {
        const string file = "assets/scfa/22338092.scfareplay";
        byte[] bytes = File.ReadAllBytes(file);
        ReplayLoadingStage stage = ReplayLoader.ProcessReplayStage(new ReplayLoadingStage.Decompressed(new MemoryStream(bytes), null));
        long bodyStart = ((ReplayLoadingStage.WithScenario)stage).Stream.BaseStream.Position;

        ReplayLayout layout = ReplayLoader.ReadLayout(new MemoryStream(bytes));

        ReplaySection header = layout.Stream[0];
        Assert.AreEqual(bodyStart, header.Offset + header.Length);
        CollectionAssert.AreEqual(
            new[] { "gameVersion", "lineBreak", "replayVersionAndMapPath", "endOfText", "mods", "scenario", "clients", "cheatsEnabled", "armies", "seed" },
            header.Children.Select(section => section.Name).ToList());
    }

    /// <summary>
    /// Checks that the sections lie one after the other from <paramref name="start"/> to
    /// <paramref name="end"/>, and each section's children within it.
    /// </summary>
    private static void AssertCover(IReadOnlyList<ReplaySection> sections, long start, long end, string where, bool allowSkipped)
    {
        long position = start;
        foreach (ReplaySection section in sections)
        {
            Assert.AreEqual(position, section.Offset, $"{section.Name} in {where} starts at {section.Offset}, after {position}");
            Assert.IsTrue(allowSkipped || section.Name != "(not read)", $"{section.Length} bytes in {where} at {section.Offset} are not read");
            if (section.Children.Count > 0)
            {
                AssertCover(section.Children, section.Offset, section.Offset + section.Length, section.Name, allowSkipped);
            }
            position += section.Length;
        }
        Assert.AreEqual(end, position, $"The sections of {where} end at {position}, not {end}");
    }
}
