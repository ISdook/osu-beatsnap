using System.Threading;
using System.Threading.Tasks;

namespace OsuBeatsnap.Core.Audio;

/// <param name="InputPath">Existing .mp3 or .ogg file.</param>
/// <param name="OutputMp3Path">Where the encoded mp3 is written (replaced atomically).</param>
/// <param name="Multiplier">The rate the player ends up with (user rate, before the 1/1.5 DT compensation).</param>
/// <param name="PreDoubleTime">Audio is slowed to <c>Multiplier / 1.5</c> because the player adds DoubleTime on top.</param>
/// <param name="ChangePitch">Shift the pitch with the speed (<c>12 * log2(Multiplier)</c> semitones) instead of keeping it.</param>
/// <param name="HighQuality">Full-quality SoundTouch + LAME STANDARD instead of -quick -naa + LAME MEDIUM.</param>
public sealed record AudioGenerationRequest(string InputPath, string OutputMp3Path, decimal Multiplier, bool PreDoubleTime, bool ChangePitch, bool HighQuality);

public interface IAudioProcessor
{
    /// <summary>
    /// Produces the tempo/pitch adjusted mp3. Every temporary file is removed whether this succeeds, fails or is cancelled.
    /// Throws <see cref="System.IO.FileNotFoundException"/> for a missing input and <see cref="System.NotSupportedException"/>
    /// for formats other than mp3/ogg.
    /// </summary>
    Task GenerateAsync(AudioGenerationRequest request, CancellationToken ct);
}

/// <summary>The decode/encode halves of the pipeline (NAudio, NVorbis, LAME) behind a seam so the orchestration is testable.</summary>
public interface IAudioCodec
{
    /// <summary>Decodes an .mp3 or .ogg to a 16-bit PCM .wav (the format SoundStretch reads).</summary>
    void DecodeToWav(string inputPath, string wavPath);

    /// <summary>Encodes a PCM .wav to mp3: <c>LAMEPreset.STANDARD</c> when <paramref name="highQuality"/>, otherwise <c>LAMEPreset.MEDIUM</c>.</summary>
    void EncodeToMp3(string wavPath, string mp3Path, bool highQuality);
}
