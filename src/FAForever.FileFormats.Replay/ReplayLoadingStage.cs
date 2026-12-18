namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// A step in loading a replay in stages: each <see cref="ReplayLoader.ProcessReplayStage(NotStarted)"/>
    /// overload takes one stage and returns the next, so a single threaded caller such as a Blazor
    /// WebAssembly app can give the thread back between steps and show progress. The order is
    /// <see cref="NotStarted"/>, <see cref="WithMetadata"/>, <see cref="Decompressed"/>,
    /// <see cref="WithScenario"/>, <see cref="AtInput"/> (repeated) and <see cref="Complete"/>;
    /// <see cref="Failed"/> can replace any of them. A raw <c>.scfareplay</c> starts at
    /// <see cref="Decompressed"/> with null metadata.
    /// </summary>
    public abstract record ReplayLoadingStage
    {
        /// <summary>
        /// A <c>.fafreplay</c> that is not read yet.
        /// </summary>
        /// <param name="Stream">The whole file.</param>
        public sealed record NotStarted(MemoryStream Stream) : ReplayLoadingStage;

        /// <summary>
        /// A <c>.fafreplay</c> whose metadata line is read.
        /// </summary>
        /// <param name="Stream">The file, positioned after the metadata line: the compressed body.</param>
        /// <param name="Metadata">The metadata line.</param>
        public sealed record WithMetadata(MemoryStream Stream, ReplayMetadata Metadata) : ReplayLoadingStage;

        /// <summary>
        /// A replay whose body is decompressed.
        /// </summary>
        /// <param name="Stream">The raw body, starting at the header.</param>
        /// <param name="Metadata">The metadata line; null for a <c>.scfareplay</c>, which has none.</param>
        public sealed record Decompressed(MemoryStream Stream, ReplayMetadata? Metadata): ReplayLoadingStage;

        /// <summary>
        /// A replay whose header is read.
        /// </summary>
        /// <param name="Stream">The body, positioned at its first input message.</param>
        /// <param name="Metadata">The metadata line; null for a <c>.scfareplay</c>.</param>
        /// <param name="Header">The header: game version, map, scenario, clients and armies.</param>
        public sealed record WithScenario(ReplayBinaryReader Stream, ReplayMetadata? Metadata, ReplayHeader Header) : ReplayLoadingStage;

        /// <summary>
        /// A replay whose input stream is partly read.
        /// </summary>
        /// <param name="Stream">The body, positioned at the next message.</param>
        /// <param name="Metadata">The metadata line; null for a <c>.scfareplay</c>.</param>
        /// <param name="Header">The header.</param>
        /// <param name="BodyInvariant">What has been read so far, and what the next batch needs to continue.</param>
        public sealed record AtInput(ReplayBinaryReader Stream, ReplayMetadata? Metadata, ReplayHeader Header, ReplayBodyInvariant BodyInvariant) : ReplayLoadingStage;

        /// <summary>
        /// A replay that is read completely.
        /// </summary>
        /// <param name="Stream">The body, at its end; the caller disposes it.</param>
        /// <param name="Metadata">The metadata line; null for a <c>.scfareplay</c>.</param>
        /// <param name="Header">The header.</param>
        /// <param name="Body">Every input message.</param>
        public sealed record Complete(ReplayBinaryReader Stream, ReplayMetadata? Metadata, ReplayHeader Header, ReplayBody Body) : ReplayLoadingStage;

        /// <summary>
        /// A step that could not be done, such as a file without metadata or a body that does not decompress.
        /// </summary>
        /// <param name="Message">What went wrong.</param>
        public sealed record Failed(string Message) : ReplayLoadingStage;
    }
}
