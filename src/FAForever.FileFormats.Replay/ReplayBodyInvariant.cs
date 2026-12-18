namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// The state of the loop that reads a replay's input stream, handed from one batch to the next so
    /// the loop can stop periodically, give the thread back and continue where it left off. That is
    /// needed in single threaded environments such as the WebAssembly runtime Blazor uses.
    /// </summary>
    /// <param name="input">The messages read so far.</param>
    /// <param name="tick">The beat reached so far.</param>
    /// <param name="source">The command source of the last SetCommandSource message.</param>
    /// <param name="inSync">Whether the clients' checksums have agreed so far.</param>
    /// <param name="hashTick">The beat of the checksum being compared, or -1 before the first.</param>
    /// <param name="hashValue">The reference checksum of <paramref name="hashTick"/>: the first client's, folded to 64 bits.</param>
    /// <param name="endOfStream">Whether the stream is read to its end.</param>
    /// <param name="startingPointOfStream">The stream position where the input starts, after the header.</param>
    /// <param name="percentageProcessed">How much of the input is read, 0 to 100.</param>
    public record ReplayBodyInvariant(List<ReplayInput> input, int tick, int source, bool inSync, int hashTick, long hashValue, bool endOfStream, long startingPointOfStream, int percentageProcessed)
    {
        /// <summary>The messages read so far, in recording order.</summary>
        public List<ReplayInput> Input { get; init; } = input;

        /// <summary>The beat reached so far, ten per second: the number of Advance messages read.</summary>
        public int Tick { get; init; } = tick;

        /// <summary>The command source (index into <see cref="ReplayHeader.Clients"/>) the next messages belong to.</summary>
        public int Source { get; init; } = source;

        /// <summary>Whether the clients' checksums have agreed so far.</summary>
        public bool InSync { get; init; } = inSync;

        /// <summary>The beat of the checksum being compared, or -1 before the first.</summary>
        public int HashTick { get; init; } = hashTick;

        /// <summary>The reference checksum of <see cref="HashTick"/>: the first client's, folded to 64 bits.</summary>
        public long HashValue { get; init; } = hashValue;

        /// <summary>Whether the stream is read to its end.</summary>
        public bool EndOfStream { get; init; } = endOfStream;

        /// <summary>The stream position where the input starts, after the header.</summary>
        public long StartingPointOfStream { get; init; } = startingPointOfStream;

        /// <summary>How much of the input is read, 0 to 100.</summary>
        public int PercentageProcessed { get; init; } = percentageProcessed;

        /// <summary>The store of command selections, carried from batch to batch.</summary>
        internal EntityIdBuffer? EntityIds { get; init; }
    }
}
