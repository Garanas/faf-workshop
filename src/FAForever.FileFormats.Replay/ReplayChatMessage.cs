namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// A chat message a player sent, from <see cref="ReplaySemantics.GetChatMessages"/>.
    /// </summary>
    /// <param name="Timestamp">When the message was sent, in whole seconds of game time (the tick divided by ten, truncated).</param>
    /// <param name="Sender">The name of the sender, as in <see cref="ReplaySource.PlayerName"/>.</param>
    /// <param name="Receiver">Who the message was addressed to: the <c>to</c> field the game's chat sends, such as "all", "allies" or "notify" (a notice rather than chat).</param>
    /// <param name="Message">The text of the message.</param>
    public record ReplayChatMessage(TimeSpan Timestamp, string Sender, string Receiver, string Message);
}
