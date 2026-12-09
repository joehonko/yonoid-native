namespace YoNoid.Core.Audio;

/// <summary>
/// N21 (decision 0015): separate volumes for music and effects. The engine plays both on the same voices, so the volume
/// goes to each voice by the sound that owns it at the moment. Read after a logic step, for the samples of that step: a
/// sound silences its voice when it is requested and starts in the next step. Presentation only: nothing here is kept in
/// the running game.
/// </summary>
public static class VoiceVolumes
{
    /// <summary>The songs and jingles are the sounds from this number on; the effects come before it.</summary>
    public const int FirstSong = 0x20;

    public static bool IsMusic(int sound) => (sound & 0x7F) >= FirstSong;

    /// <summary>
    /// The gain of each voice (<see cref="VoiceTrace"/>'s order). The triangle always follows the music: no effect of the
    /// game is heard on it, and it rests at a level above zero, where a change of owner would click.
    /// </summary>
    public static void Gains(SoundEngine engine, float music, float effects, Span<float> gains)
    {
        gains[0] = Of(engine.SoundOn(0));
        gains[1] = Of(engine.SoundOn(1));
        gains[2] = music;
        gains[3] = Of(engine.SoundOn(3));
        gains[4] = 1f;   // the sample level: the game never plays it

        float Of(int sound) => IsMusic(sound) ? music : effects;
    }
}
