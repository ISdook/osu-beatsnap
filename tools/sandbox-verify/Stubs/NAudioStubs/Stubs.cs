using System;
using System.IO;

namespace NAudio.Wave
{
    public class WaveFormat { }
    public interface IWaveProvider { WaveFormat WaveFormat { get; } }
    public interface ISampleProvider { WaveFormat WaveFormat { get; } }

    public abstract class WaveStream : Stream, IWaveProvider
    {
        public abstract WaveFormat WaveFormat { get; }
    }

    public class Mp3FileReader : WaveStream
    {
        public Mp3FileReader(string fileName) { throw new NotSupportedException("sandbox stub"); }
        public override WaveFormat WaveFormat => null;
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => 0; public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }

    public class WaveFileReader : WaveStream
    {
        public WaveFileReader(string fileName) { throw new NotSupportedException("sandbox stub"); }
        public override WaveFormat WaveFormat => null;
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => 0; public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }

    public class WaveFileWriter
    {
        public static void CreateWaveFile(string filename, IWaveProvider source) { throw new NotSupportedException("sandbox stub"); }
        public static void CreateWaveFile16(string filename, ISampleProvider sourceProvider) { throw new NotSupportedException("sandbox stub"); }
    }
}

namespace NAudio.Vorbis
{
    public class VorbisWaveReader : NAudio.Wave.WaveStream, NAudio.Wave.ISampleProvider
    {
        public VorbisWaveReader(string fileName) { throw new NotSupportedException("sandbox stub"); }
        public override NAudio.Wave.WaveFormat WaveFormat => null;
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => 0; public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }
}

namespace NAudio.Lame
{
    public enum LAMEPreset { MEDIUM = 0, STANDARD = 1 }

    public class LameMP3FileWriter : Stream
    {
        public LameMP3FileWriter(string outFileName, NAudio.Wave.WaveFormat format, LAMEPreset quality) { throw new NotSupportedException("sandbox stub"); }
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => 0; public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }
}
