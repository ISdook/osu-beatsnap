using System;
using System.IO;
using NAudio.Lame;
using NAudio.Vorbis;
using NAudio.Wave;

namespace OsuBeatsnap.Core.Audio;

/// <summary>Real codec: Mp3FileReader / VorbisWaveReader -> 16-bit wav, and wav -> mp3 through LAME (libmp3lame.64.dll).</summary>
public sealed class NAudioCodec : IAudioCodec
{
    public void DecodeToWav(string inputPath, string wavPath)
    {
        string ext = Path.GetExtension(inputPath).ToLowerInvariant();
        if (ext == ".mp3")
        {
            using (var reader = new Mp3FileReader(inputPath))
                WaveFileWriter.CreateWaveFile(wavPath, reader);   // Mp3FileReader already yields 16-bit PCM
        }
        else if (ext == ".ogg")
        {
            using (var reader = new VorbisWaveReader(inputPath))   // 32-bit float samples
                WaveFileWriter.CreateWaveFile16(wavPath, reader);  // convert to 16-bit PCM for SoundStretch / LAME
        }
        else
        {
            throw new NotSupportedException("unsupported audio format '" + ext + "' (only .mp3 and .ogg are supported)");
        }
    }

    public void EncodeToMp3(string wavPath, string mp3Path, bool highQuality)
    {
        using (var reader = new WaveFileReader(wavPath))
        using (var writer = new LameMP3FileWriter(mp3Path, reader.WaveFormat, highQuality ? LAMEPreset.STANDARD : LAMEPreset.MEDIUM))
            reader.CopyTo(writer);
    }
}
