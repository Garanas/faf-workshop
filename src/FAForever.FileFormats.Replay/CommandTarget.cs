namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// What an order is aimed at: <see cref="None"/>, an <see cref="Entity"/> or a <see cref="Position"/>.
    /// </summary>
    public interface CommandTarget
    {
        /// <summary>
        /// An order without a target, such as stop.
        /// </summary>
        public record None() : CommandTarget;

        /// <summary>
        /// An order aimed at an entity, such as attack, reclaim and repair.
        /// </summary>
        /// <param name="EntityId">The targeted entity. Its family (<see cref="ReplayEntityId.GetFamily"/>)
        /// says what it is: an own or allied unit, a prop (reclaim), or a recon blip (an enemy as the
        /// player saw it on radar or in vision; attack, capture, overcharge).</param>
        public record Entity(int EntityId) : CommandTarget;

        /// <summary>
        /// An order aimed at a place on the map, such as (attack) move, patrol and ground assist.
        /// </summary>
        /// <param name="X">The world coordinate to the right.</param>
        /// <param name="Y">The height.</param>
        /// <param name="Z">The world coordinate downwards (see <see cref="ReplayAnalysis.MapPosition"/>).</param>
        public record Position(float X, float Y, float Z) : CommandTarget;
    }
}
