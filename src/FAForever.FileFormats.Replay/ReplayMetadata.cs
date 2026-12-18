using System.Text.Json.Serialization;

namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// The metadata of a <c>.fafreplay</c>: the JSON on the first line of the file, written by the FAF
    /// server. The members mirror the JSON keys, with the same mixed-case names on purpose. A
    /// <c>.scfareplay</c> has none. Only the keys below are read; the line has more (such as
    /// <c>featured_mod_versions</c> and <c>teams</c>).
    /// </summary>
    public record ReplayMetadata() {

        /// <summary>Whether the server marked the replay complete (the key <c>complete</c>).</summary>
        [JsonPropertyName("complete")]
        public bool Complete { get; init; }

        /// <summary>The key of the featured mod the game ran, such as "faf" (<c>featured_mod</c>).</summary>
        [JsonPropertyName("featured_mod")]
        public string FeaturedMod { get; init; }

        /// <summary>When the game ended, in unix seconds (<c>game_end</c>).</summary>
        [JsonPropertyName("game_end")]
        public double game_end { get; init; }

        /// <summary>The game's type as the server wrote it (<c>game_type</c>): "0" or "UNKNOWN" in the test replays.</summary>
        [JsonPropertyName("game_type")]
        public string GameType { get; init; }

        /// <summary>The name of the player who hosted the game.</summary>
        [JsonPropertyName("host")]
        public string host { get; init; }

        /// <summary>When the game launched, in unix seconds.</summary>
        [JsonPropertyName("launched_at")]
        public double launched_at { get; init; }

        /// <summary>
        /// The folder name of the map, such as "scmp_009". For a generated map the server writes
        /// "None"; the map path of the header names it (see <see cref="ReplayHeader.MapPath"/>).
        /// </summary>
        [JsonPropertyName("mapname")]
        public string mapname { get; init; }

        /// <summary>The number of players the server counted.</summary>
        [JsonPropertyName("num_players")]
        public int num_players { get; init; }

        /// <summary>The name of the player whose game recorded the replay.</summary>
        [JsonPropertyName("recorder")]
        public string recorder { get; init; }

        /// <summary>The game's state on the server when the replay was written: "PLAYING" or "CLOSED" in the test replays.</summary>
        [JsonPropertyName("state")]
        public string state { get; init; }

        /// <summary>The title the host gave the game.</summary>
        [JsonPropertyName("title")]
        public string title { get; init; }

        /// <summary>The FAF game id: the number in the replay's vault address and file name.</summary>
        [JsonPropertyName("uid")]
        public int uid { get; init; }

        /// <summary>How the body is compressed: "zstd", or null for the older base64 and zlib body.</summary>
        [JsonPropertyName("compression")]
        public string compression { get; init; }

        /// <summary>The version of the metadata format: 2 in the test replays with a zstd body, 0 where the key is absent.</summary>
        [JsonPropertyName("version")]
        public int version { get; init; }
    }
}
